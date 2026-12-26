using Expenses.Domain.Entities;

namespace Expenses.Application.Dtos;

/// <summary>A family as an administrator sees one: never anything about what its members bought.</summary>
public sealed record FamilyView(int Id, string Name, int MemberCount)
{
    public static FamilyView Of(Family family, int memberCount) => new(family.Id, family.Name, memberCount);
}
