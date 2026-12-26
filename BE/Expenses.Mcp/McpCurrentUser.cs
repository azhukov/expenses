using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;

namespace Expenses.Mcp;

/// <summary>
/// Whom an MCP tool call acts as (add-users D4, D9), established for each call by the filter
/// <see cref="ExpensesMcpServer"/> registers, before the tool runs.
/// </summary>
public sealed class McpCurrentUser : ICurrentUser
{
    private User? _user;

    public int Id => Established.Id;

    public string Email => Established.Email;

    public bool IsAdmin => Established.IsAdmin;

    public int? FamilyId => Established.FamilyId;

    private User Established => _user
        ?? throw new InvalidOperationException("No user has been established for this tool call.");

    public void Establish(User user) => _user = user;
}
