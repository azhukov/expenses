namespace Expenses.Application.Interfaces;

/// <summary>
/// One transaction per use case; the aggregate is saved whole (D16).
/// </summary>
public interface IUnitOfWork
{
    Task SaveChanges(CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <paramref name="work"/> inside one database transaction and commits when it returns, or
    /// rolls back when it throws. For a use case whose check and write must not be interleaved by
    /// another request's, such as the last-administrator guard (add-users D11): a lock taken inside
    /// is held until the commit. The work still calls <see cref="SaveChanges"/> itself.
    /// </summary>
    Task<T> InTransaction<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default);
}
