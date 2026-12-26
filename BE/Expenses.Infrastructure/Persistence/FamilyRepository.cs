using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Expenses.Infrastructure.Persistence;

/// <summary>The families users can be in (add-families D1).</summary>
internal sealed class FamilyRepository(ExpensesDbContext context) : IFamilyRepository
{
    public async Task<Family?> FindById(int id, CancellationToken cancellationToken = default)
        => await context.Families.FirstOrDefaultAsync(family => family.Id == id, cancellationToken);

    /// <summary>
    /// Folded by the database on both sides, so that this and the unique index on <c>lower(name)</c>
    /// cannot disagree about which names are the same.
    /// </summary>
    public async Task<Family?> FindByName(string name, CancellationToken cancellationToken = default)
        => await context.Families
            .FromSql($"SELECT * FROM families WHERE lower(name) = lower({name})")
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Family>> List(CancellationToken cancellationToken = default)
        => await context.Families.OrderBy(family => family.Name).ToListAsync(cancellationToken);

    public async Task Add(Family family, CancellationToken cancellationToken = default)
        => await context.Families.AddAsync(family, cancellationToken);

    public void Remove(Family family) => context.Families.Remove(family);
}
