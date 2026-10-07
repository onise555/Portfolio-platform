using Folio.Api.Common;
using Folio.Application.Abstractions;
using Folio.Domain.Common;

namespace Folio.Api.Infrastructure;

/// <summary>
/// The three fields a public form carries for the guard, and nothing a person fills in.
///
/// <para><see cref="Website"/> is the honeypot: a field the page hides and a script fills,
/// because scripts fill every field. <see cref="FormOpenedAt"/> is when the page rendered the
/// form, because a person takes longer than two seconds to write anything and a script does not.
/// <see cref="TurnstileToken"/> is the challenge's answer, checked only when a secret is
/// configured. All three are optional on the wire so a client that predates them still posts;
/// the timing check runs when the timestamp is sent, the challenge when it is switched on, and
/// the honeypot always - an absent honeypot is an empty one.</para>
/// </summary>
public interface IFormGuarded
{
    string? Website { get; }
    DateTimeOffset? FormOpenedAt { get; }
    string? TurnstileToken { get; }
}

/// <summary>
/// SPEC 7.3: Turnstile + honeypot + timing on every form a stranger can post to.
///
/// <para>An endpoint filter rather than three checks in two handlers: the handlers are about
/// feedback and about the CV, and whether the thing posting is a person is a question about the
/// request, asked the same way at every door. It runs after binding, so it reads the parsed
/// body, and before the handler, so a refused submission costs no query.</para>
///
/// <para>Two codes. <c>form.bot_suspected</c> for the honeypot and the timing, which are both
/// "this was not a person"; <c>form.turnstile_failed</c> for the challenge, because a person can
/// fail that - a token that expired while they typed - and the remedy is different.</para>
/// </summary>
public sealed class FormGuardFilter : IEndpointFilter
{
    /// <summary>Nobody writes a sentence in under this; a script posts in under this every time.</summary>
    public static readonly TimeSpan MinimumFill = TimeSpan.FromSeconds(2);

    public static readonly Error BotSuspected = new("form.bot_suspected",
        "This submission looks automated; reload the page and send it again.");

    public static readonly Error TurnstileFailed = new("form.turnstile_failed",
        "The human check did not pass; complete it and send again.");

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var form = context.Arguments.OfType<IFormGuarded>().FirstOrDefault();
        if (form is null) return await next(context);

        var services = context.HttpContext.RequestServices;
        var clock = services.GetRequiredService<IDateTimeProvider>();

        if (!string.IsNullOrWhiteSpace(form.Website))
            return ApiResults.Problem(BotSuspected);

        // The timestamp is the visitor's clock and the comparison is this one's. A clock that runs
        // ahead puts the form's opening in the future, which says nothing about who filled it in;
        // refusing it refused every person whose laptop was a few seconds fast.
        if (form.FormOpenedAt is { } opened && clock.UtcNow - opened is var elapsed
            && elapsed >= TimeSpan.Zero && elapsed < MinimumFill)
            return ApiResults.Problem(BotSuspected);

        var turnstile = services.GetRequiredService<ITurnstileVerifier>();

        if (turnstile.IsEnabled
            && !await turnstile.Verify(form.TurnstileToken, context.HttpContext.RequestAborted))
            return ApiResults.Problem(TurnstileFailed);

        return await next(context);
    }
}

public static class FormGuard
{
    /// <summary>Puts the guard on a route whose body implements <see cref="IFormGuarded"/>.</summary>
    public static TBuilder GuardedAgainstBots<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter<TBuilder, FormGuardFilter>();
}
