using Expenses.Application.Services;

namespace Expenses.Application.Tests.Users;

/// <summary>
/// Scenarios from user-accounts, "An MCP key is long, random and stored only as a hash": "Keys are
/// distinct and well formed", and the hash that is all that is ever stored (add-users D9).
/// </summary>
public sealed class McpKeysTests
{
    private const string UrlSafe = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

    [Fact]
    public void Keys_are_distinct_and_well_formed()
    {
        var keys = Enumerable.Range(0, 1_000).Select(_ => McpKeys.Generate()).ToList();

        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.All(keys, key =>
        {
            Assert.StartsWith(McpKeys.Prefix, key, StringComparison.Ordinal);
            Assert.All(key[McpKeys.Prefix.Length..], character => Assert.Contains(character, UrlSafe));
        });
    }

    [Fact]
    public void A_key_carries_at_least_256_bits()
    {
        string body = McpKeys.Generate()[McpKeys.Prefix.Length..];

        // Six bits per base64url character.
        Assert.True(body.Length * 6 >= 256, $"{body.Length} characters carry fewer than 256 bits.");
    }

    [Fact]
    public void A_hash_is_64_lower_case_hex_digits()
    {
        string hash = McpKeys.Hash(McpKeys.Generate());

        Assert.Equal(64, hash.Length);
        Assert.All(hash, character => Assert.Contains(character, "0123456789abcdef"));
    }

    [Fact]
    public void The_same_key_always_hashes_the_same()
    {
        string key = McpKeys.Generate();

        Assert.Equal(McpKeys.Hash(key), McpKeys.Hash(key));
    }

    [Fact]
    public void The_hash_is_SHA_256_of_the_key()
    {
        // Known answer: SHA-256("abc").
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", McpKeys.Hash("abc"));
    }

    [Fact]
    public void The_hash_does_not_contain_the_key()
    {
        string key = McpKeys.Generate();

        Assert.DoesNotContain(key[McpKeys.Prefix.Length..], McpKeys.Hash(key), StringComparison.Ordinal);
    }
}
