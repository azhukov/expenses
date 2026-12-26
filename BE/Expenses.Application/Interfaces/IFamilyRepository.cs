using Expenses.Domain.Entities;

namespace Expenses.Application.Interfaces;

/// <summary>The families users can be in (add-families D1). Who is in one is held on the user.</summary>
public interface IFamilyRepository
{
    Task<Family?> FindById(int id, CancellationToken cancellationToken = default);

    /// <summary>Compared without regard to letter case, as the unique index is.</summary>
    Task<Family?> FindByName(string name, CancellationToken cancellationToken = default);

    /// <summary>Every family, by name.</summary>
    Task<IReadOnlyList<Family>> List(CancellationToken cancellationToken = default);

    Task Add(Family family, CancellationToken cancellationToken = default);

    void Remove(Family family);
}
