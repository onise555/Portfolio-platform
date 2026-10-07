using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Site;

namespace Folio.Application.Common;

/// <summary>
/// When a public address changes, the old one keeps working: an owner redirect from where it was
/// to where it is now, written as part of the same save.
///
/// <para>A piece already does this through its slug-redirect store. Pages and throughlines did
/// not - a throughline's own comment reasoned that threads were shared by hand and never indexed,
/// which stopped being true the day the sitemap listed them. The owner redirects are the
/// mechanism that exists for exactly this and that the site's 404 already resolves, so a move is
/// one of those rather than a second table.</para>
///
/// <para>Three things keep the table honest. A redirect away from the new address is removed,
/// because that address is live again (renaming back undoes the first move rather than looping).
/// Redirects that pointed at the old address are pointed at the new one, so a chain never forms.
/// And a redirect that already leaves the old address is retargeted rather than duplicated.</para>
/// </summary>
internal static class AddressMoves
{
    public static async Task<Result> Record(
        IRedirectRepository redirects, PortfolioId portfolioId, string from, string to,
        IDateTimeProvider clock, CancellationToken ct)
    {
        // The store matches the stored, normalised form exactly, so the lookups use it too.
        if (Redirect.NormalisePath(from) is not { } source || Redirect.NormalisePath(to) is not { } target)
            return Result.Ok();
        if (string.Equals(source, target, StringComparison.Ordinal)) return Result.Ok();

        var live = await redirects.ForPath(portfolioId, target, ct);
        if (live is not null) redirects.Remove(live);

        // The list is a read, not the rows a save writes, so each one that has to change is
        // loaded on its own: a retarget made on the list's copy would never reach the table.
        foreach (var listed in (await redirects.ListByPortfolio(portfolioId, ct))
                     .Where(r => string.Equals(r.ToPath, source, StringComparison.Ordinal) && r.Id != live?.Id))
        {
            if (await redirects.GetById(listed.Id, ct) is not { } pointing) continue;
            var retargeted = pointing.Retarget(target, pointing.StatusCode);
            if (retargeted.IsFailure) redirects.Remove(pointing);   // it would now point at itself
        }

        if (await redirects.ForPath(portfolioId, source, ct) is { } existing)
            return existing.Retarget(target, 301);

        var made = Redirect.Create(portfolioId, source, target, 301, clock);
        if (made.IsFailure) return made;
        redirects.Add(made.Value);
        return Result.Ok();
    }
}
