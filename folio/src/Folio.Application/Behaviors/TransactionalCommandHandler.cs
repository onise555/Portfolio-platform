using Folio.Application.Abstractions;
using Folio.Domain.Common;

namespace Folio.Application.Behaviors;

/// <summary>
/// A command that deliberately writes outside its own transaction.
///
/// <para>Marking one is a decision, not a convenience. The only correct reason is that the write
/// must survive the command failing - which is true of exactly one thing in this system, and the
/// reason is written on the handler that claims it.</para>
/// </summary>
public interface IWritesOutsideTransaction;

/// <summary>
/// One transaction per command, with the outbox inside it.
///
/// <para>Most handlers already call <c>SaveChanges</c> once, and the outbox interceptor writes
/// its rows in that same call - so for those this changes nothing. What it fixes is the handler
/// that saves twice: without an enclosing transaction those are two commits, and a failure
/// between them leaves half the command applied with nothing to say so.</para>
///
/// <para><b>The opt-out is the interesting part.</b> <c>SignInHandler</c> records a failed
/// attempt and then returns a failure. If that ran inside a transaction the decorator rolled back
/// on failure, the lockout counter would be rolled back too - and a lockout that forgets every
/// failed attempt is not a lockout. So a command may declare
/// <see cref="IWritesOutsideTransaction"/> and keep its own commit boundary.</para>
///
/// <para>The transaction is only rolled back when the handler <em>throws</em>. A returned failure
/// is an answer, not a crash, and some answers are meant to persist: the lockout above is one,
/// and a parked outbox message is another. Rolling back on every failed <c>Result</c> would make
/// every deliberate write-on-failure silently vanish.</para>
/// </summary>
public sealed class TransactionalCommandHandler<TCommand, TResult> : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    private readonly ICommandHandler<TCommand, TResult> _inner;
    private readonly IUnitOfWork _uow;

    public TransactionalCommandHandler(ICommandHandler<TCommand, TResult> inner, IUnitOfWork uow)
    {
        _inner = inner;
        _uow = uow;
    }

    public async Task<Result<TResult>> Handle(TCommand command, CancellationToken ct)
    {
        if (command is IWritesOutsideTransaction) return await _inner.Handle(command, ct);

        // Already inside one - a command invoked from another, or a test that opened its own.
        // Joining rather than nesting, because a nested transaction that "commits" while the
        // outer one later rolls back is the worst of both.
        if (_uow.HasActiveTransaction) return await _inner.Handle(command, ct);

        await _uow.BeginTransaction(ct);

        try
        {
            var result = await _inner.Handle(command, ct);
            await _uow.CommitTransaction(ct);
            return result;
        }
        catch
        {
            await _uow.RollbackTransaction(ct);
            throw;
        }
    }
}
