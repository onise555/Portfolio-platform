using Folio.Domain.Common;
using Folio.Infrastructure.Persistence.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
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
