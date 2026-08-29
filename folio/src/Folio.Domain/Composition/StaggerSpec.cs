using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record StaggerSpec
{
    private StaggerSpec(Duration step, StaggerFrom from, StaggerOrder order)
    {
        Step = step;
        From = from;
        Order = order;
    }

    public Duration Step { get; }
    public StaggerFrom From { get; }
    public StaggerOrder Order { get; }

    public static Result<StaggerSpec> Create(Duration step, StaggerFrom from, StaggerOrder order) =>
        Result<StaggerSpec>.Ok(new StaggerSpec(step, from, order));
}
