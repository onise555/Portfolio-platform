namespace Folio.Application.Abstractions;

/// <summary>
/// The acting user for the current request. Commands still carry an explicit ActorId — that
/// keeps them self-contained and testable — but ambient concerns such as the audit trail
/// need the actor without threading it through every signature.
/// </summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
}
