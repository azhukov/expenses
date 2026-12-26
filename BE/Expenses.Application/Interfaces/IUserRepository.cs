using Expenses.Domain.Entities;

namespace Expenses.Application.Interfaces;

/// <summary>Who the ledger admits (add-users D1).</summary>
public interface IUserRepository
{
    Task<User?> FindById(int id, CancellationToken cancellationToken = default);

    /// <summary>Compared in lower case, as every address is stored.</summary>
    Task<User?> FindByEmail(string email, CancellationToken cancellationToken = default);

    /// <summary>The user whose MCP key hashes to this, if any (add-users D9).</summary>
    Task<User?> FindByMcpKeyHash(string hash, CancellationToken cancellationToken = default);

    /// <summary>
    /// The administrator with the lowest identifier: whom a request acts as when sign-in is switched
    /// off in Development (add-users D4).
    /// </summary>
    Task<User?> FindFirstAdministrator(CancellationToken cancellationToken = default);

    /// <summary>Every user, by address.</summary>
    Task<IReadOnlyList<User>> List(CancellationToken cancellationToken = default);

    /// <summary>
    /// How many administrators there are, with their rows locked until the unit of work commits, so
    /// that two demotions racing each other cannot both see another administrator remaining
    /// (add-users D11). Call inside <see cref="IUnitOfWork.InTransaction"/>.
    /// </summary>
    Task<int> CountAdministratorsForUpdate(CancellationToken cancellationToken = default);

    /// <summary>Everyone in a family, by address (add-families D2).</summary>
    Task<IReadOnlyList<User>> ListMembers(int familyId, CancellationToken cancellationToken = default);

    /// <summary>How many users each family has; one without members is absent.</summary>
    Task<IReadOnlyDictionary<int, int>> CountMembers(CancellationToken cancellationToken = default);

    Task Add(User user, CancellationToken cancellationToken = default);

    void Remove(User user);
}
