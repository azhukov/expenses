using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;

namespace Expenses.Application.Services;

/// <summary>
/// Whom an MCP key belongs to (add-users D9). Both MCP transports ask this, the HTTP one for every
/// request and the stdio one for every tool call, so a regenerated key or a deleted user is refused
/// from the next call on. The key is hashed before the lookup and never kept or logged.
/// </summary>
public sealed class McpKeyAuthentication(IUserRepository users)
{
    /// <summary>The user holding <paramref name="key"/>, or null when it is blank or nobody holds it.</summary>
    public async Task<User?> Resolve(string? key, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(key)
            ? null
            : await users.FindByMcpKeyHash(McpKeys.Hash(key.Trim()), cancellationToken);
}
