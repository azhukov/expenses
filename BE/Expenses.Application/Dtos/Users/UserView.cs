using Expenses.Domain.Entities;

namespace Expenses.Application.Dtos;

/// <summary>A user as an administrator sees one. Whether a key exists, never the key or its hash (add-users D9).</summary>
public sealed record UserView(int Id, string Email, bool IsAdmin, bool HasMcpKey)
{
    public static UserView Of(User user) => new(user.Id, user.Email, user.IsAdmin, user.HasMcpKey);
}
