namespace Folio.Domain.Common;

public readonly record struct UserId(Guid Value)
{
    public static UserId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct PortfolioId(Guid Value)
{
    public static PortfolioId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct WorkItemId(Guid Value)
{
    public static WorkItemId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct BlockId(Guid Value)
{
    public static BlockId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct MediaId(Guid Value)
{
    public static MediaId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct TagId(Guid Value)
{
    public static TagId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct TechnologyId(Guid Value)
{
    public static TechnologyId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct SiteSettingsId(Guid Value)
{
    public static SiteSettingsId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct PageId(Guid Value)
{
    public static PageId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct RedirectId(Guid Value)
{
    public static RedirectId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct SpecPresetId(Guid Value)
{
    public static SpecPresetId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct MediaUploadId(Guid Value)
{
    public static MediaUploadId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct MediaCollectionId(Guid Value)
{
    public static MediaCollectionId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct ThreadId(Guid Value)
{
    public static ThreadId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct SnapshotId(Guid Value)
{
    public static SnapshotId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct DisciplineId(Guid Value)
{
    public static DisciplineId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct ToolId(Guid Value)
{
    public static ToolId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct FeedbackId(Guid Value)
{
    public static FeedbackId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct ShareLinkId(Guid Value)
{
    public static ShareLinkId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct PresentationProfileId(Guid Value)
{
    public static PresentationProfileId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct ConversationId(Guid Value)
{
    public static ConversationId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct PushSubscriptionId(Guid Value)
{
    public static PushSubscriptionId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct NotificationSettingsId(Guid Value)
{
    public static NotificationSettingsId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct EmailSuppressionId(Guid Value)
{
    public static EmailSuppressionId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct VisitSessionId(Guid Value)
{
    public static VisitSessionId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct VisitRollupId(Guid Value)
{
    public static VisitRollupId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public readonly record struct SignInSessionId(Guid Value)
{
    public static SignInSessionId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}
