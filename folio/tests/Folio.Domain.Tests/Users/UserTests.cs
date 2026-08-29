using Folio.Domain.Common;
using Folio.Domain.Users;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class UserTests
{
    public static void Run()
    {
        Check.Section("Users");

        var clock = new FixedClock();

        Check.Fails(User.Register(EmailAddress.Create("onise@example.com").Value, "  ", UserRole.Owner, clock),
            "user.name", "blank display name rejected");

        var user = User.Register(EmailAddress.Create("onise@example.com").Value, "Onise", UserRole.Owner, clock).Value;
        Check.True(user.Status == UserStatus.Active, "registered user is active");
        Check.True(user.DomainEvents.Any(e => e is UserRegistered), "registration raised UserRegistered");
        Check.Ok(user.Suspend("abuse report"), "active user suspended");
        Check.Fails(user.Suspend(null), "user.not_active", "double suspension rejected");
        Check.Ok(user.Reactivate(), "suspended user reactivated");
        Check.Fails(user.Reactivate(), "user.not_suspended", "double reactivation rejected");
    }
}
