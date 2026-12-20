using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Expenses.Integration.Tests.Harness;

/// <summary>
/// Google-shaped ID tokens signed with a key generated for this test run, and the OpenID
/// configuration that makes the host trust that key in place of Google's (add-google-sign-in D4).
/// </summary>
/// <remarks>
/// The host is pointed at this configuration through DI in the harness only. Nothing in the
/// host's own settings can name another key or issuer, so production cannot be talked into trusting
/// one.
/// </remarks>
public static class GoogleTokens
{
    public const string ClientId = "test-client.apps.googleusercontent.com";

    public const string Owner = "owner@example.com";

    public const string Issuer = "https://accounts.google.com";

    /// <summary>The spelling Google also uses, without a scheme.</summary>
    public const string BareIssuer = "accounts.google.com";

    private static readonly RsaSecurityKey s_trusted = NewKey("trusted");

    /// <summary>A key the host has never been told about: a token signed with it is a forgery.</summary>
    public static readonly RsaSecurityKey Untrusted = NewKey("untrusted");

    /// <summary>What Google's discovery document would say, with this run's key as its only key.</summary>
    public static OpenIdConnectConfiguration Configuration()
    {
        var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
        configuration.SigningKeys.Add(s_trusted);
        return configuration;
    }

    /// <summary>
    /// An ID token as Google would issue it for <paramref name="email"/>, valid for an hour, unless a
    /// parameter says otherwise.
    /// </summary>
    public static string Issue(
        string email = Owner,
        string issuer = Issuer,
        string audience = ClientId,
        DateTime? expires = null,
        bool? emailVerified = true,
        RsaSecurityKey? key = null)
    {
        DateTime expiry = expires ?? DateTime.UtcNow.AddHours(1);

        var claims = new Dictionary<string, object>
        {
            ["sub"] = "1000" + Math.Abs(email.ToUpperInvariant().GetHashCode(StringComparison.Ordinal)),
            ["email"] = email,
        };

        if (emailVerified is bool verified)
        {
            claims["email_verified"] = verified;
        }

        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = expiry.AddHours(-1),
            NotBefore = expiry.AddHours(-1),
            Expires = expiry,
            Claims = claims,
            SigningCredentials = new SigningCredentials(key ?? s_trusted, SecurityAlgorithms.RsaSha256),
        });
    }

    private static RsaSecurityKey NewKey(string id) => new(RSA.Create(2048)) { KeyId = id };
}
