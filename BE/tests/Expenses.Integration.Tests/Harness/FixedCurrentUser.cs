using Expenses.Application.Interfaces;

namespace Expenses.Integration.Tests.Harness;

/// <summary>
/// Whom a use case acts as when a test resolves it from the composition root rather than through a
/// host, which is what would otherwise establish the user (add-users D4).
/// </summary>
public sealed class FixedCurrentUser(int id, bool isAdmin = true, int? familyId = null) : ICurrentUser
{
    public int Id { get; } = id;

    public string Email => GoogleTokens.Owner;

    public bool IsAdmin { get; } = isAdmin;

    public int? FamilyId { get; } = familyId;
}
