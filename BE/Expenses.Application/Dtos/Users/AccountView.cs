using Expenses.Domain.Entities;

namespace Expenses.Application.Dtos;

/// <summary>The signed-in user's own account: whether they hold an MCP key, never the key (add-users).</summary>
public sealed record AccountView(string Email, bool IsAdmin, bool HasMcpKey, FamilyReference? Family)
{
    public static AccountView Of(User user, FamilyReference? family)
        => new(user.Email, user.IsAdmin, user.HasMcpKey, family);
}
