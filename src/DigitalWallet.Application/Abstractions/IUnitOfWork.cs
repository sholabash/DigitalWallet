namespace DigitalWallet.Application.Abstractions;

/// <summary>
/// Saves every change made during a request in ONE database transaction:
/// either everything is saved or nothing is.
/// </summary>
public interface IUnitOfWork
{
    /// <exception cref="Common.ConcurrencyConflictException">Another request changed the same wallet first.</exception>
    /// <exception cref="Common.DuplicateKeyException">A unique rule (e.g. same email) was broken.</exception>
    Task CommitAsync(CancellationToken cancellationToken);

    /// <summary>Forgets every loaded object, so a retry starts from fresh data.</summary>
    void Clear();
}
