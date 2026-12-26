using Expenses.Application.Dtos;
using Expenses.Application.Services;

namespace Expenses.Integration.Tests.Harness;

/// <summary>What a read may cover, for a test that calls a repository itself (add-families D2).</summary>
public static class Reaching
{
    /// <summary>One user's own purchases, and nobody else's.</summary>
    public static LedgerReach Only(int userId) => new LedgerReaches(new FixedCurrentUser(userId), users: null!).Mine;
}
