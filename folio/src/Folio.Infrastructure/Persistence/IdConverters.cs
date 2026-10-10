using Folio.Domain.Common;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Folio.Infrastructure.Persistence;

public sealed class PortfolioIdConverter : ValueConverter<PortfolioId, Guid>
{
    public PortfolioIdConverter() : base(v => v.Value, v => new PortfolioId(v)) { }
}

public sealed class WorkItemIdConverter : ValueConverter<WorkItemId, Guid>
{
    public WorkItemIdConverter() : base(v => v.Value, v => new WorkItemId(v)) { }
}

public sealed class MediaIdConverter : ValueConverter<MediaId, Guid>
{
    public MediaIdConverter() : base(v => v.Value, v => new MediaId(v)) { }
}

public sealed class FeedbackIdConverter : ValueConverter<FeedbackId, Guid>
{
    public FeedbackIdConverter() : base(v => v.Value, v => new FeedbackId(v)) { }
}

public sealed class ShareLinkIdConverter : ValueConverter<ShareLinkId, Guid>
{
    public ShareLinkIdConverter() : base(v => v.Value, v => new ShareLinkId(v)) { }
}

public sealed class UserIdConverter : ValueConverter<UserId, Guid>
{
    public UserIdConverter() : base(v => v.Value, v => new UserId(v)) { }
}

public sealed class PresentationProfileIdConverter : ValueConverter<PresentationProfileId, Guid>
{
    public PresentationProfileIdConverter() : base(v => v.Value, v => new PresentationProfileId(v)) { }
}

public sealed class SiteSettingsIdConverter : ValueConverter<SiteSettingsId, Guid>
{
    public SiteSettingsIdConverter() : base(v => v.Value, v => new SiteSettingsId(v)) { }
}

public sealed class PageIdConverter : ValueConverter<PageId, Guid>
{
    public PageIdConverter() : base(v => v.Value, v => new PageId(v)) { }
}

public sealed class RedirectIdConverter : ValueConverter<RedirectId, Guid>
{
    public RedirectIdConverter() : base(v => v.Value, v => new RedirectId(v)) { }
}

public sealed class SpecPresetIdConverter : ValueConverter<SpecPresetId, Guid>
{
    public SpecPresetIdConverter() : base(v => v.Value, v => new SpecPresetId(v)) { }
}

public sealed class MediaUploadIdConverter : ValueConverter<MediaUploadId, Guid>
{
    public MediaUploadIdConverter() : base(v => v.Value, v => new MediaUploadId(v)) { }
}

public sealed class MediaCollectionIdConverter : ValueConverter<MediaCollectionId, Guid>
{
    public MediaCollectionIdConverter() : base(v => v.Value, v => new MediaCollectionId(v)) { }
}

public sealed class ThreadIdConverter : ValueConverter<ThreadId, Guid>
{
    public ThreadIdConverter() : base(v => v.Value, v => new ThreadId(v)) { }
}

public sealed class SnapshotIdConverter : ValueConverter<SnapshotId, Guid>
{
    public SnapshotIdConverter() : base(v => v.Value, v => new SnapshotId(v)) { }
}

public sealed class BlockIdConverter : ValueConverter<BlockId, Guid>
{
    public BlockIdConverter() : base(v => v.Value, v => new BlockId(v)) { }
}

public sealed class DisciplineIdConverter : ValueConverter<DisciplineId, Guid>
{
    public DisciplineIdConverter() : base(v => v.Value, v => new DisciplineId(v)) { }
}

public sealed class TechnologyIdConverter : ValueConverter<TechnologyId, Guid>
{
    public TechnologyIdConverter() : base(v => v.Value, v => new TechnologyId(v)) { }
}

public sealed class ToolIdConverter : ValueConverter<ToolId, Guid>
{
    public ToolIdConverter() : base(v => v.Value, v => new ToolId(v)) { }
}

public sealed class TagIdConverter : ValueConverter<TagId, Guid>
{
    public TagIdConverter() : base(v => v.Value, v => new TagId(v)) { }
}

public sealed class ConversationIdConverter : ValueConverter<ConversationId, Guid>
{
    public ConversationIdConverter() : base(v => v.Value, v => new ConversationId(v)) { }
}

public sealed class NotificationSettingsIdConverter : ValueConverter<NotificationSettingsId, Guid>
{
    public NotificationSettingsIdConverter() : base(v => v.Value, v => new NotificationSettingsId(v)) { }
}

public sealed class EmailSuppressionIdConverter : ValueConverter<EmailSuppressionId, Guid>
{
    public EmailSuppressionIdConverter() : base(v => v.Value, v => new EmailSuppressionId(v)) { }
}

public sealed class VisitSessionIdConverter : ValueConverter<VisitSessionId, Guid>
{
    public VisitSessionIdConverter() : base(v => v.Value, v => new VisitSessionId(v)) { }
}

public sealed class VisitRollupIdConverter : ValueConverter<VisitRollupId, Guid>
{
    public VisitRollupIdConverter() : base(v => v.Value, v => new VisitRollupId(v)) { }
}

public sealed class SignInSessionIdConverter : ValueConverter<SignInSessionId, Guid>
{
    public SignInSessionIdConverter() : base(v => v.Value, v => new SignInSessionId(v)) { }
}
