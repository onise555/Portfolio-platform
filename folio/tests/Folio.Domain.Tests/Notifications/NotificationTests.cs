using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Notifications;
using Folio.Domain.Sharing;
using Folio.Domain.Taxonomy;
using Folio.Domain.Users;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// The notification rules SPEC 5 specifies, and the one decision inside them that has to be got
/// right: what quiet hours are allowed to silence.
/// </summary>
public static class NotificationTests
{
    public static void Run()
    {
        Check.Section("Notifications / quiet hours");

        Check.Fails(QuietHours.Create(new TimeOnly(23, 0), new TimeOnly(23, 0)),
            "notification.quiet_hours",
            "a window that starts and ends at the same moment is refused - it means nothing or everything");

        // The window everybody actually configures wraps past midnight, which is exactly the
        // case a naive from <= now && now < to gets wrong.
        var night = QuietHours.Create(new TimeOnly(23, 0), new TimeOnly(8, 0)).Value;

        Check.True(night.Covers(new TimeOnly(23, 30)), "just before midnight is inside the window");
        Check.True(night.Covers(new TimeOnly(3, 0)), "and so is the middle of the night");
        Check.True(night.Covers(new TimeOnly(7, 59)), "right up to the end");
        Check.True(!night.Covers(new TimeOnly(8, 0)), "the end itself is outside, so the window is half-open");
        Check.True(!night.Covers(new TimeOnly(12, 0)), "and midday is plainly outside");

        var daytime = QuietHours.Create(new TimeOnly(9, 0), new TimeOnly(17, 0)).Value;
        Check.True(daytime.Covers(new TimeOnly(12, 0)), "a window that does not wrap still works");
        Check.True(!daytime.Covers(new TimeOnly(20, 0)), "and excludes what is outside it");

        Check.Section("Notifications / preferences");

        Check.Fails(
            NotificationPreference.Create(NotificationKind.NewFeedback, Array.Empty<Channel>(), null, Urgency.Low),
            "notification.channels", "a preference with no channel is refused");

        Check.Fails(
            NotificationPreference.Create(NotificationKind.NewFeedback,
                new[] { Channel.Telegram, Channel.Telegram }, null, Urgency.Low),
            "notification.channels_duplicate", "and a duplicated channel");

        var feedback = NotificationPreference.Create(
            NotificationKind.NewFeedback, new[] { Channel.Telegram, Channel.Email }, night, Urgency.Normal).Value;

        Check.True(!feedback.ShouldDeliver(Urgency.Low, new TimeOnly(12, 0)),
            "an event below the minimum urgency is not delivered even at midday");
        Check.True(feedback.ShouldDeliver(Urgency.Normal, new TimeOnly(12, 0)),
            "one at the minimum is");
        Check.True(!feedback.ShouldDeliver(Urgency.Normal, new TimeOnly(3, 0)),
            "and waits when it arrives inside quiet hours");

        // The decision worth asserting on its own. A build that broke the site at two in the
        // morning is the thing worth being woken for, and a quiet-hours rule that silenced it
        // would make the whole mechanism untrustworthy.
        Check.True(feedback.ShouldDeliver(Urgency.High, new TimeOnly(3, 0)),
            "but high urgency ignores quiet hours, which is the point of having a level");

        Check.Section("Notifications / routing");

        var settings = NotificationSettings.Create(PortfolioId.New()).Value;
        Check.True(settings.Route(NotificationKind.NewFeedback, Urgency.High, new TimeOnly(12, 0)).Count == 0,
            "nothing is routed before anything is configured");

        Check.Ok(settings.Set(feedback), "a preference is set");
        Check.True(settings.Preferences.Count == 1, "and stored");

        // Telegram is dropped rather than attempted when the bot was never connected: handing an
        // unroutable message to the outbox would retry it five times and park it, which reads in
        // the log as a broken integration rather than an unfinished setup.
        var beforeConnecting = settings.Route(NotificationKind.NewFeedback, Urgency.Normal, new TimeOnly(12, 0));
        Check.True(beforeConnecting.Count == 1 && beforeConnecting[0] == Channel.Email,
            "Telegram is dropped while the bot is unconnected, and email still goes");

        Check.Fails(settings.ConnectTelegram("  "), "notification.telegram_chat", "a blank chat id is refused");
        Check.Ok(settings.ConnectTelegram(" 12345678 "), "the bot is connected");
        Check.True(settings.TelegramChatId == "12345678", "and the chat id is trimmed");

        var afterConnecting = settings.Route(NotificationKind.NewFeedback, Urgency.Normal, new TimeOnly(12, 0));
        Check.True(afterConnecting.Count == 2, "now both channels are routed");

        Check.True(settings.Route(NotificationKind.NewFeedback, Urgency.Normal, new TimeOnly(3, 0)).Count == 0,
            "quiet hours silence the routine case entirely");
        Check.True(settings.Route(NotificationKind.NewFeedback, Urgency.High, new TimeOnly(3, 0)).Count == 2,
            "and the urgent one still gets through");

        Check.True(settings.Route(NotificationKind.BuildFailed, Urgency.High, new TimeOnly(12, 0)).Count == 0,
            "a kind with no preference routes nowhere, rather than defaulting to everywhere");

        // Upsert, because two rules for one kind could disagree about the same event.
        var quieter = NotificationPreference.Create(
            NotificationKind.NewFeedback, new[] { Channel.Email }, null, Urgency.High).Value;

        Check.Ok(settings.Set(quieter), "the same kind can be reconfigured");
        Check.True(settings.Preferences.Count == 1, "which replaces rather than adds a second rule");
        Check.True(settings.Route(NotificationKind.NewFeedback, Urgency.Normal, new TimeOnly(12, 0)).Count == 0,
            "and the new minimum urgency takes effect");

        Check.Ok(settings.DisconnectTelegram(), "the bot can be disconnected");
        Check.Ok(settings.DisconnectTelegram(), "and disconnecting twice is not an error - it is already off");

        Check.Fails(settings.Remove(NotificationKind.BuildFailed),
            "notification.not_configured", "removing a preference that was never set is refused");
        Check.Ok(settings.Remove(NotificationKind.NewFeedback), "an existing one is removed");
        Check.True(settings.Preferences.Count == 0, "and is gone");

        Addresses();
    }

    /// <summary>
    /// The two addresses SMS and web push never had. Both channels could be chosen on the
    /// settings page from the day it existed and were dropped on every notice, because the
    /// settings had nowhere to keep a phone number or a browser.
    /// </summary>
    private static void Addresses()
    {
        Check.Section("Notifications / a phone number for SMS");

        var clock = new FixedClock();
        var settings = NotificationSettings.Create(new PortfolioId(Guid.NewGuid())).Value;

        Check.Fails(settings.SetPhoneNumber("0555 12 34 56"), "notification.phone",
            "a number without a country code is refused - a gateway would have to guess one");
        Check.Fails(settings.SetPhoneNumber("+0995555123456"), "notification.phone",
            "and so is one whose country code starts with a zero");
        Check.Fails(settings.SetPhoneNumber("+995 555 12 34 56 78 90"), "notification.phone",
            "and one with more digits than E.164 allows");
        Check.Fails(settings.SetPhoneNumber(null), "notification.phone", "and no number at all");

        Check.Ok(settings.SetPhoneNumber("+995 (555) 12-34-56"), "a number written the way people write them is accepted");
        Check.True(settings.PhoneNumber == "+995555123456",
            $"and stored the way a gateway dials it ({settings.PhoneNumber})");

        Check.Ok(settings.ClearPhoneNumber(), "it can be cleared");
        Check.True(settings.PhoneNumber is null, "after which there is none");
        Check.Ok(settings.ClearPhoneNumber(), "and clearing twice is not an error");

        Check.Section("Notifications / the browsers web push goes to");

        Check.Fails(settings.AddPushSubscription("http://push.example/abc", "key", "auth", clock),
            "notification.push_endpoint", "an endpoint that is not https is refused");
        Check.Fails(settings.AddPushSubscription("not a url", "key", "auth", clock),
            "notification.push_endpoint", "and so is one that is not a URL");
        Check.Fails(settings.AddPushSubscription("https://push.example/abc", "", "auth", clock),
            "notification.push_keys", "a subscription without its keys cannot carry a payload later, so it is refused now");

        var first = settings.AddPushSubscription("https://push.example/abc", "p256dh-1", "auth-1", clock);
        Check.Ok(first, "a browser subscribes");
        Check.True(settings.PushSubscriptions.Count == 1
                   && settings.PushSubscriptions[0].Endpoint == "https://push.example/abc"
                   && settings.PushSubscriptions[0].P256dh == "p256dh-1",
            "and is kept with its endpoint and keys");

        var again = settings.AddPushSubscription("https://push.example/abc", "p256dh-2", "auth-2", clock);
        Check.Ok(again, "the same endpoint subscribing again is accepted");
        Check.True(again.Value == first.Value && settings.PushSubscriptions.Count == 1
                   && settings.PushSubscriptions[0].P256dh == "p256dh-2",
            "as the same browser: the keys are replaced, the id is kept, and there is still one");

        Check.Ok(settings.AddPushSubscription("https://push.example/def", "k", "a", clock), "a second browser subscribes");
        Check.True(settings.PushSubscriptions.Count == 2, "and both are kept");

        for (var i = settings.PushSubscriptions.Count; i < NotificationSettings.MaxPushSubscriptions; i++)
            settings.AddPushSubscription($"https://push.example/{i}", "k", "a", clock);

        Check.Fails(settings.AddPushSubscription("https://push.example/one-too-many", "k", "a", clock),
            "notification.push_limit", $"the {NotificationSettings.MaxPushSubscriptions + 1}th is refused");

        Check.Ok(settings.RemovePushSubscription(first.Value), "a browser can be removed by its id");
        Check.True(settings.PushSubscriptions.All(s => s.Id != first.Value), "and is gone");
        Check.Fails(settings.RemovePushSubscription(first.Value), "notification.push_not_found",
            "removing it again names what is missing");

        Check.Section("Notifications / a channel with no address is not routed");

        var routed = NotificationSettings.Create(new PortfolioId(Guid.NewGuid())).Value;
        routed.Set(NotificationPreference.Create(
            NotificationKind.NewFeedback, new[] { Channel.Sms, Channel.WebPush, Channel.Email }, null, Urgency.Low).Value);

        var noon = new TimeOnly(12, 0);

        Check.True(routed.Route(NotificationKind.NewFeedback, Urgency.Normal, noon).SequenceEqual(new[] { Channel.Email }),
            "with no phone and no browser, only email is routed");

        routed.SetPhoneNumber("+995555123456");
        Check.True(routed.Route(NotificationKind.NewFeedback, Urgency.Normal, noon).Contains(Channel.Sms),
            "SMS joins once there is a number");

        routed.AddPushSubscription("https://push.example/abc", "k", "a", clock);
        Check.True(routed.Route(NotificationKind.NewFeedback, Urgency.Normal, noon).Contains(Channel.WebPush),
            "and web push once there is a browser");
    }
}

/// <summary>
/// Passkeys: SPEC 7.2 puts them ahead of TOTP and well ahead of the password, because a passkey
/// cannot be phished. The rule worth asserting hardest is the sign counter - it is the only
/// thing that detects a credential having been cloned.
/// </summary>
public static class PasskeyTests
{
    public static void Run()
    {
        Check.Section("Passkeys / registration");

        var clock = new FixedClock();
        byte[] credentialId = [1, 2, 3, 4];
        byte[] publicKey = [9, 9, 9];

        Check.Fails(Passkey.Create(null, publicKey, 0, Guid.NewGuid(), "key", clock.UtcNow),
            "passkey.credential", "a passkey without a credential id is refused");
        Check.Fails(Passkey.Create([], publicKey, 0, Guid.NewGuid(), "key", clock.UtcNow),
            "passkey.credential", "and an empty one");
        Check.Fails(Passkey.Create(credentialId, null, 0, Guid.NewGuid(), "key", clock.UtcNow),
            "passkey.public_key", "a passkey without a public key is refused");
        Check.Fails(
            Passkey.Create(credentialId, publicKey, 0, Guid.NewGuid(),
                new string('n', Passkey.MaxNameLength + 1), clock.UtcNow),
            "passkey.name", "an over-long name is refused");

        var unnamed = Passkey.Create(credentialId, publicKey, 0, Guid.NewGuid(), "  ", clock.UtcNow).Value;
        Check.True(unnamed.Name == "Passkey", "a blank name falls back to a usable default");

        var passkey = Passkey.Create(credentialId, publicKey, 5, Guid.NewGuid(), "  Work laptop  ", clock.UtcNow).Value;
        Check.True(passkey.Name == "Work laptop", "the name is trimmed");
        Check.True(passkey.LastUsedAt is null, "a fresh passkey has never been used");

        Check.Section("Passkeys / the sign counter detects a clone");

        clock.Advance(TimeSpan.FromMinutes(1));
        Check.Ok(passkey.RecordUse(6, clock.UtcNow), "a counter that advanced is accepted");
        Check.True(passkey.SignCount == 6 && passkey.LastUsedAt == clock.UtcNow, "and is recorded");

        // The whole point of the counter. An authenticator increments it on every assertion, so
        // a repeat or a lower value means the same credential exists in two places.
        Check.Fails(passkey.RecordUse(6, clock.UtcNow),
            "passkey.cloned", "the same counter twice is refused");
        Check.Fails(passkey.RecordUse(3, clock.UtcNow),
            "passkey.cloned", "and a counter that went backwards");
        Check.True(passkey.SignCount == 6, "a refused use does not move the counter");

        // Zero is the documented exception: it is what an authenticator reports when it does not
        // implement the counter at all, and refusing those would lock out most platform passkeys.
        Check.Ok(passkey.RecordUse(0, clock.UtcNow),
            "zero is accepted, because it means the authenticator does not count at all");

        Check.Fails(passkey.Rename(" "), "passkey.name", "a blank rename is refused");
        Check.Ok(passkey.Rename("Phone"), "renaming is allowed");
        Check.True(passkey.Name == "Phone", "and takes effect");

        Check.Section("Passkeys / on the account");

        var user = User.Register(
            EmailAddress.Create("owner@example.com").Value, "Onise", UserRole.Owner, clock).Value;

        Check.True(!user.HasPasskey, "an account starts with none");

        var first = Passkey.Create(credentialId, publicKey, 0, Guid.NewGuid(), "Laptop", clock.UtcNow).Value;
        Check.Ok(user.AddPasskey(first), "one is registered");
        Check.True(user.HasPasskey, "and the account now has one");

        // Two rows for one authenticator would each carry an independent counter, and the stale
        // one would then look exactly like a clone of the fresh one.
        var duplicate = Passkey.Create(credentialId, [7, 7], 0, Guid.NewGuid(), "Same key", clock.UtcNow).Value;
        Check.Fails(user.AddPasskey(duplicate),
            "passkey.duplicate", "the same authenticator cannot be registered twice");

        Check.True(user.FindPasskey(credentialId) is not null, "it can be found by its credential id");
        Check.True(user.FindPasskey([9, 9, 9, 9]) is null, "and an unknown id finds nothing");

        // Renamed through the account rather than on the passkey it hands back: the list is one
        // stored column, and an item edited where it stands compares equal to itself, so the
        // rename has to arrive as a different item for the change to be seen and saved.
        var renameStamp = user.SecurityStamp;
        var beforeRename = user.FindPasskey(credentialId);
        Check.Fails(user.RenamePasskey([4, 5, 6], "Phone"), "passkey.not_found",
            "renaming one the account does not have is refused");
        Check.Fails(user.RenamePasskey(credentialId, "   "), "passkey.name",
            "and so is renaming one to nothing");
        Check.Ok(user.RenamePasskey(credentialId, "  Work laptop  "), "the owner renames theirs");
        Check.True(user.FindPasskey(credentialId)!.Name == "Work laptop", "and the new name is trimmed and kept");
        Check.True(!ReferenceEquals(user.FindPasskey(credentialId), beforeRename) && beforeRename!.Name == "Laptop",
            "as a new item in the list, with the old one untouched - which is what the change check sees");
        Check.True(user.SecurityStamp == renameStamp,
            "and no session ends over a name");

        var stampBefore = user.SecurityStamp;
        Check.Fails(user.RemovePasskey([4, 5, 6]), "passkey.not_found", "removing an unknown one is refused");
        Check.Ok(user.RemovePasskey(credentialId), "the owner removes theirs");
        Check.True(!user.HasPasskey, "and it is gone");

        // Removing a lost device has to actually sign that device out, or "remove" means nothing.
        Check.True(user.SecurityStamp != stampBefore,
            "removing a passkey rotates the security stamp, so sessions on it stop working");

        Check.Section("Email suppression / bounces are not all the same");

        var suppressionClock = new FixedClock();

        Check.Fails(EmailSuppression.Create("not-an-address", SuppressionReason.HardBounce, null, suppressionClock),
            "email.invalid", "a suppression needs a real address");

        var hard = EmailSuppression.Create(
            "  GONE@Example.COM  ", SuppressionReason.HardBounce, "550 no such user", suppressionClock).Value;

        Check.True(hard.Address == "gone@example.com",
            "the address is stored lower case, or a capital letter would defeat the whole list");
        Check.True(hard.ExpiresAt is null, "a hard bounce is permanent");
        Check.True(hard.IsActive(suppressionClock), "and active immediately");

        // A soft bounce is a full mailbox or a server having a bad day. Treating it like a hard
        // bounce would permanently lose an address that is perfectly reachable next week.
        var soft = EmailSuppression.Create(
            "full@example.com", SuppressionReason.SoftBounce, "452 mailbox full", suppressionClock).Value;

        Check.True(soft.ExpiresAt is not null, "a soft bounce expires");
        Check.True(soft.IsActive(suppressionClock), "and is active until it does");

        suppressionClock.Advance(EmailSuppression.SoftBounceCooldown + TimeSpan.FromHours(1));
        Check.True(!soft.IsActive(suppressionClock), "after the cooldown it stops suppressing");
        Check.True(hard.IsActive(suppressionClock), "while the hard bounce still does");

        // An address that keeps soft-bouncing is an address that is gone, whatever the server
        // said the first time.
        Check.Ok(soft.Escalate(SuppressionReason.SoftBounce, "452 again", suppressionClock),
            "a repeat soft bounce escalates");
        Check.True(soft.Reason == SuppressionReason.HardBounce && soft.ExpiresAt is null,
            "into a permanent one");

        var complaint = EmailSuppression.Create(
            "angry@example.com", SuppressionReason.Complaint, "marked as spam", suppressionClock).Value;

        Check.Ok(hard.Lift(), "a bounce can be lifted by hand");
        Check.True(!hard.IsActive(suppressionClock), "and stops suppressing");

        // The one signal that must stick. Un-suppressing somebody who reported spam is how a
        // sender ends up blocked outright.
        Check.Fails(complaint.Lift(),
            "suppression.complaint", "an address that reported spam cannot be un-suppressed");
        Check.True(complaint.IsActive(suppressionClock), "and stays suppressed");
    }
}

/// <summary>
/// The four field tasks from BUILD-PLAN S1 that were still open: M14, M15, M17, M18. Each one is
/// a record that something was true at a moment - who consented to what, who a link was for, what
/// a technology points at, which night belongs to which person.
/// </summary>
public static class PlannedFieldTests
{
    public static void Run()
    {
        Check.Section("M14 / feedback records what was consented to, not only that it was");

        var clock = new FixedClock();
        var portfolio = PortfolioId.New();
        var moderator = UserId.New();

        var wording = "I agree that my name and this text may appear on the public site.";

        var testimonial = Feedback.Submit(
            portfolio, FeedbackPolicy.Default, FeedbackTarget.ForPortfolio(), FeedbackKind.Testimonial,
            Author.Create("Nino").Value, Rating.Create(5).Value,
            FeedbackBody.Create("Delivered a difficult integration on time.").Value, clock,
            consentsToPublication: true, consentText: wording).Value;

        // A timestamp alone says consent happened. It does not say to what - and if the form's
        // wording later changes, every stored timestamp silently starts meaning something its
        // author never read.
        Check.True(testimonial.ConsentedAt is not null, "consent is timestamped");
        Check.True(testimonial.ConsentText == wording, "and the exact wording is kept with it");

        Check.True(testimonial.PublishedAt is null, "it is not published yet");
        Check.True(testimonial.ModeratedBy is null, "and nobody has moderated it");

        clock.Advance(TimeSpan.FromDays(3));
        Check.Ok(testimonial.Approve(clock, moderator), "the owner approves it");

        Check.True(testimonial.PublishedAt == clock.UtcNow, "publication is stamped when it happens");
        Check.True(testimonial.ModeratedBy == moderator && testimonial.ModeratedAt == clock.UtcNow,
            "and the moderation is attributed - approving a testimonial puts a name on a page");

        // The two dates are genuinely different, which is why both exist.
        Check.True(testimonial.ConsentedAt < testimonial.PublishedAt,
            "consent and publication are separate moments, three days apart here");

        var imported = Feedback.Import(
            portfolio, FeedbackTarget.ForPortfolio(), FeedbackKind.Testimonial,
            Author.Create("Giorgi").Value, null,
            FeedbackBody.Create("Carried over from a public review elsewhere.").Value, clock).Value;

        Check.True(imported.ConsentText is not null && imported.ConsentText.Contains("Imported", StringComparison.Ordinal),
            "an imported testimonial says so in its own consent record, rather than looking like one given here");

        Check.Section("M15 / a share link leans, it does not hide");

        var backend = DisciplineId.New();
        var owner = UserId.New();

        var link = ShareLink.Create(
            portfolio, "Bank of Georgia - .NET", clock.UtcNow.AddDays(14), clock,
            Array.Empty<WorkItemId>(), "Two projects match your posting.", AudienceLens.Recruiter,
            includesDrafts: false, scopedTo: null,
            focus: backend, createdBy: owner, privateNote: "  Met at the meetup; wants backend.  ").Value;

        Check.True(link.Link.Focus == backend, "the link carries the discipline it leans toward");
        Check.True(link.Link.CreatedBy == owner, "and who minted it, so the list is prunable");
        Check.True(link.Link.PrivateNote == "Met at the meetup; wants backend.",
            "the owner's own note is trimmed and kept - it is why the link was sent, not part of it");

        var plain = ShareLink.Create(
            portfolio, "General", clock.UtcNow.AddDays(7), clock,
            Array.Empty<WorkItemId>(), null, AudienceLens.None).Value;

        Check.True(plain.Link.Focus is null && plain.Link.CreatedBy is null && plain.Link.PrivateNote is null,
            "and all three are optional, so an ordinary link is unchanged");

        Check.Section("M17 / a technology's URL is a fact about the technology");

        var tech = Technology.Create("PostgreSQL", "postgresql", TechCategory.Database).Value;
        Check.True(tech.WebsiteUrl is null && tech.Icon is null, "it starts with neither");

        Check.Fails(tech.SetPresentation("not a url", null),
            "url.invalid", "a malformed website is refused");
        Check.Fails(tech.SetPresentation(null, new string('i', Technology.MaxIconLength + 1)),
            "taxonomy.icon", "and an over-long icon key");

        Check.Ok(tech.SetPresentation("https://www.postgresql.org", "  postgres  "),
            "a valid pair is accepted");
        Check.True(tech.WebsiteUrl?.Value == "https://www.postgresql.org", "the url is stored");
        Check.True(tech.Icon == "postgres", "and the icon key is trimmed");

        // Stored once on the taxonomy rather than repeated per work item, which is how forty
        // items end up with thirty-eight spellings of the same link.
        Check.Ok(tech.SetPresentation(null, null), "both can be cleared");
        Check.True(tech.WebsiteUrl is null && tech.Icon is null, "and clearing removes them");

        var tool = Tool.Create("Blender", "blender", ToolCategory.Design).Value;
        Check.Ok(tool.SetPresentation("https://www.blender.org", "blender"), "a tool takes the same pair");
        Check.True(tool.WebsiteUrl?.Value == "https://www.blender.org", "and stores it");

        Check.Section("M18 / the account's own preferences");

        var user = User.Register(
            EmailAddress.Create("owner@example.com").Value, "Onise", UserRole.Owner, clock).Value;

        Check.True(user.TimeZone == "UTC" && user.Locale == "en",
            "an account starts with defaults rather than nulls");

        Check.Fails(user.SetPreferences("  ", "ka", null), "user.time_zone", "a blank time zone is refused");
        Check.Fails(user.SetPreferences("Asia/Tbilisi", "georgian", null),
            "user.locale", "and a locale that is not a language tag");

        Check.Ok(user.SetPreferences("Asia/Tbilisi", "ka", MediaId.New()), "a valid set is accepted");
        Check.True(user.TimeZone == "Asia/Tbilisi" && user.Locale == "ka", "and stored");
        Check.True(user.Avatar is not null, "including the admin avatar");

        Check.Ok(user.SetPreferences("Europe/London", "en-GB", null),
            "a regional locale is accepted, because en-GB is a real answer");
    }

}
