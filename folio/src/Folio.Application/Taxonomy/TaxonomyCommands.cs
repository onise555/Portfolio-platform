using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Media;

namespace Folio.Application.Taxonomy;

// BUILD-PLAN M17: a technology's website and icon are facts about the technology, so they live
// on the taxonomy and are edited there rather than repeated on every work item that uses it.

public sealed record SetTechnologyPresentationCommand(
    Guid ActorId, Guid TechnologyId, string? WebsiteUrl, string? Icon,
    // The library image to draw as the mark; null keeps the icon key alone.
    Guid? MarkId = null) : ICommand<bool>;

public sealed record SetToolPresentationCommand(
    Guid ActorId, Guid ToolId, string? WebsiteUrl, string? Icon, Guid? MarkId = null) : ICommand<bool>;

public sealed class SetTechnologyPresentationHandler : ICommandHandler<SetTechnologyPresentationCommand, bool>
{
    private readonly ITechnologyRepository _technologies;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    private readonly IMediaAssetRepository _media;

    public SetTechnologyPresentationHandler(
        ITechnologyRepository technologies, IUserRepository users, IUnitOfWork uow, IMediaAssetRepository media)
    {
        _technologies = technologies;
        _users = users;
        _uow = uow;
        _media = media;
    }

    public async Task<Result<bool>> Handle(SetTechnologyPresentationCommand c, CancellationToken ct)
    {
        // Shared vocabulary: one list for the whole system, so only an administrator edits it.
        var actor = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var technology = await _technologies.GetById(new TechnologyId(c.TechnologyId), ct);
        if (technology is null) return Result<bool>.Fail(ApplicationErrors.TechnologyNotFound);

        var mark = await Marks.Resolve(_media, c.MarkId, ct);
        if (mark.IsFailure) return Result<bool>.Fail(mark.Error);

        var set = technology.SetPresentation(c.WebsiteUrl, c.Icon, mark.Value);
        if (set.IsFailure) return Result<bool>.Fail(set.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class SetToolPresentationHandler : ICommandHandler<SetToolPresentationCommand, bool>
{
    private readonly IToolRepository _tools;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    private readonly IMediaAssetRepository _media;

    public SetToolPresentationHandler(IToolRepository tools, IUserRepository users, IUnitOfWork uow, IMediaAssetRepository media)
    {
        _tools = tools;
        _users = users;
        _uow = uow;
        _media = media;
    }

    public async Task<Result<bool>> Handle(SetToolPresentationCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var tool = await _tools.GetById(new ToolId(c.ToolId), ct);
        if (tool is null) return Result<bool>.Fail(ApplicationErrors.ToolNotFound);

        var mark = await Marks.Resolve(_media, c.MarkId, ct);
        if (mark.IsFailure) return Result<bool>.Fail(mark.Error);

        var set = tool.SetPresentation(c.WebsiteUrl, c.Icon, mark.Value);
        if (set.IsFailure) return Result<bool>.Fail(set.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

/// <summary>
/// The one check a mark needs: it is an image the library holds. Ownership is not asked - the
/// vocabulary is one list for the whole system and only an administrator edits it.
/// </summary>
internal static class Marks
{
    public static async Task<Result<MediaId?>> Resolve(IMediaAssetRepository media, Guid? markId, CancellationToken ct)
    {
        if (markId is not { } id) return Result<MediaId?>.Ok(null);

        var image = await media.GetById(new MediaId(id), ct);
        if (image is null) return Result<MediaId?>.Fail(ApplicationErrors.MediaNotFound);
        if (image.Kind != MediaKind.Image)
            return Result<MediaId?>.Fail(new Error("taxonomy.mark_kind", "A mark is an image; a video or a model cannot stand for a brand."));

        return Result<MediaId?>.Ok(image.Id);
    }
}

