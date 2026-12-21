using Expenses.Application.Services;
using Npgsql;

namespace Expenses.Integration.Tests.Harness;

/// <summary>Users every migrated test database has.</summary>
public static class TestUsers
{
    /// <summary>
    /// The first administrator: the placeholder the <c>AddUsers</c> migration creates as the table's
    /// first row, claimed by <see cref="GoogleTokens.Owner"/> once a host has started (add-users D2).
    /// </summary>
    public const int First = 1;

    /// <summary>
    /// The MCP key the first user holds in every test database. Fixed rather than generated, so that
    /// giving it to the user again never invalidates a host another test already started with it.
    /// </summary>
    public const string FirstMcpKey = "exk_integration-tests-first-user-key";

    /// <summary>Gives <see cref="First"/> the <see cref="FirstMcpKey"/>, in a database already migrated.</summary>
    public static async Task GiveFirstUserTheTestKey(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("UPDATE users SET mcp_key_hash = @hash WHERE id = @id", connection);
        command.Parameters.AddWithValue("hash", McpKeys.Hash(FirstMcpKey));
        command.Parameters.AddWithValue("id", First);
        await command.ExecuteNonQueryAsync();
    }
}
