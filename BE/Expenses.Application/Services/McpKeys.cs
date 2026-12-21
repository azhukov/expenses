using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Expenses.Application.Services;

/// <summary>
/// The MCP key an assistant presents to act as a user (add-users D9): 256 bits from a
/// cryptographically secure source, written URL-safe behind a fixed prefix so that a leaked key is
/// recognisable to a secret scanner and to a person reading a log. Only <see cref="Hash"/> of it is
/// ever stored. A plain SHA-256 is right for a key this random: a slow hash protects guessable
/// passwords, and here would only make every lookup slow and unindexable.
/// </summary>
public static class McpKeys
{
    public const string Prefix = "exk_";

    /// <summary>A new key: <see cref="Prefix"/> then 32 random bytes, base64url without padding.</summary>
    public static string Generate()
        => Prefix + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(KeyBytes));

    /// <summary>The SHA-256 of the key's UTF-8 bytes, as 64 lower-case hex digits.</summary>
    public static string Hash(string key)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    /// <summary>256 bits, encoded as 43 characters.</summary>
    private const int KeyBytes = 32;
}
