using Expenses.Domain.Entities;

namespace Expenses.Application.Dtos;

/// <summary>The family a user is in, as their account and the list of users state it (add-families).</summary>
public sealed record FamilyReference(int Id, string Name)
{
    public static FamilyReference Of(Family family) => new(family.Id, family.Name);
}
