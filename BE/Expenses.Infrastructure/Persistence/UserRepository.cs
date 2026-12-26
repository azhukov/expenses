using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Expenses.Infrastructure.Persistence;

/// <summary>Who the ledger admits (add-users D1).</summary>
internal sealed class UserRepository(ExpensesDbContext context) : IUserRepository
{
    public async Task<User?> FindById(int id, CancellationToken cancellationToken = default)
        => await context.Users.FirstOrDefaultAsync(user => user.Id == id, cancellationToken);

    public async Task<User?> FindByEmail(string email, CancellationToken cancellationToken = default)
        => await context.Users.FirstOrDefaultAsync(user => user.Email == email, cancellationToken);

    /// <summary>An equality on the partial unique index over the hash (D9).</summary>
    public async Task<User?> FindByMcpKeyHash(string hash, CancellationToken cancellationToken = default)
        => await context.Users.FirstOrDefaultAsync(user => user.McpKeyHash == hash, cancellationToken);

    public async Task<User?> FindFirstAdministrator(CancellationToken cancellationToken = default)
        => await context.Users
            .Where(user => user.IsAdmin)
            .OrderBy(user => user.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<User>> List(CancellationToken cancellationToken = default)
        => await context.Users.OrderBy(user => user.Email).ToListAsync(cancellationToken);

    /// <summary>
    /// <c>FOR UPDATE</c> cannot lock an aggregate, so the administrators' identifiers are read under
    /// the lock and counted here. The locks last until the surrounding transaction ends (D11).
    /// </summary>
    public async Task<int> CountAdministratorsForUpdate(CancellationToken cancellationToken = default)
        => (await context.Database
            .SqlQueryRaw<int>("SELECT id AS \"Value\" FROM users WHERE is_admin FOR UPDATE")
            .ToListAsync(cancellationToken)).Count;

    public async Task Add(User user, CancellationToken cancellationToken = default)
        => await context.Users.AddAsync(user, cancellationToken);

    public async Task<IReadOnlyList<User>> ListMembers(int familyId, CancellationToken cancellationToken = default)
        => await context.Users
            .Where(user => user.FamilyId == familyId)
            .OrderBy(user => user.Email)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<int, int>> CountMembers(CancellationToken cancellationToken = default)
        => await context.Users
            .Where(user => user.FamilyId != null)
            .GroupBy(user => user.FamilyId!.Value)
            .ToDictionaryAsync(members => members.Key, members => members.Count(), cancellationToken);

    public void Remove(User user) => context.Users.Remove(user);
}
