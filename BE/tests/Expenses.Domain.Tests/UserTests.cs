using Expenses.Domain.Entities;

namespace Expenses.Domain.Tests;

/// <summary>
/// Scenarios from user-accounts: "A user is identified by an email address" (an address is reported
/// in lower case; a malformed address is refused) and the key half of "A user regenerates their own
/// MCP key".
/// </summary>
public sealed class UserTests
{
    [Fact]
    public void An_address_is_reported_in_lower_case()
    {
        var user = User.Create("  New.Person@Example.com ");

        Assert.Equal("new.person@example.com", user.Email);
    }

    [Fact]
    public void A_new_user_is_not_an_administrator_and_holds_no_key()
    {
        var user = User.Create("friend@example.com");

        Assert.False(user.IsAdmin);
        Assert.False(user.HasMcpKey);
        Assert.Null(user.McpKeyHash);
    }

    [Theory]
    [InlineData("friend")]
    [InlineData("@example.com")]
    [InlineData("friend@")]
    [InlineData("a@b@example.com")]
    [InlineData("fri end@example.com")]
    [InlineData("   ")]
    public void A_malformed_address_is_refused(string email)
    {
        var error = Assert.Throws<ArgumentException>(() => User.Create(email));

        Assert.Equal("email", error.ParamName);
    }

    [Fact]
    public void Administrator_can_be_granted_and_revoked()
    {
        var user = User.Create("friend@example.com");

        user.GrantAdministrator();
        Assert.True(user.IsAdmin);

        user.RevokeAdministrator();
        Assert.False(user.IsAdmin);
    }

    [Fact]
    public void Replacing_the_key_hash_replaces_the_previous_one()
    {
        var user = User.Create("friend@example.com");

        user.ReplaceMcpKeyHash("aa01");
        user.ReplaceMcpKeyHash("bb02");

        Assert.True(user.HasMcpKey);
        Assert.Equal("bb02", user.McpKeyHash);
    }

    [Fact]
    public void A_blank_key_hash_is_refused()
    {
        var user = User.Create("friend@example.com");

        var error = Assert.Throws<ArgumentException>(() => user.ReplaceMcpKeyHash("  "));

        Assert.Equal("hash", error.ParamName);
    }
}
