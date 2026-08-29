using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record SpringSpec
{
    private SpringSpec(decimal mass, decimal stiffness, decimal damping, decimal initialVelocity)
    {
        Mass = mass;
        Stiffness = stiffness;
        Damping = damping;
        InitialVelocity = initialVelocity;
    }

    public decimal Mass { get; }
    public decimal Stiffness { get; }
    public decimal Damping { get; }
    public decimal InitialVelocity { get; }

    public static Result<SpringSpec> Create(decimal mass, decimal stiffness, decimal damping, decimal initialVelocity = 0m)
    {
        if (mass <= 0 || stiffness <= 0 || damping <= 0)
            return Result<SpringSpec>.Fail(new Error("easing.spring_params",
                "Spring mass, stiffness and damping must all be positive."));
        return Result<SpringSpec>.Ok(new SpringSpec(mass, stiffness, damping, initialVelocity));
    }
}
