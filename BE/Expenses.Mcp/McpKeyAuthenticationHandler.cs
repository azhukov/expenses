using System.Security.Claims;
using System.Text.Encodings.Web;
using Expenses.Application.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Expenses.Mcp;

/// <summary>
/// <c>Authorization: Bearer exk_…</c> on each HTTP request (add-users D9). Looked up on every request,
/// so a regenerated key is refused from the next one. A refusal says only that a key is needed, in the
/// interface's error shape; the failure reason the framework logs never contains the key.
/// </summary>
internal sealed class McpKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private const string BearerPrefix = "Bearer ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? header = Request.Headers.Authorization;

        if (header is null || !header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        string key = header[BearerPrefix.Length..].Trim();
        var user = await Context.RequestServices.GetRequiredService<McpKeyAuthentication>().Resolve(key, Context.RequestAborted);

        if (user is null)
        {
            return AuthenticateResult.Fail("The MCP key belongs to no user.");
        }

        var identity = new ClaimsIdentity(
            [new Claim(McpSignIn.KeyClaim, key), new Claim(ClaimTypes.NameIdentifier, user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))],
            McpSignIn.Scheme);

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), McpSignIn.Scheme));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "Bearer";

        await Response.WriteAsJsonAsync(new
        {
            code = "auth.unauthenticated",
            message = "An MCP key is required: send one generated in the browser client's settings as a bearer token.",
            fields = new Dictionary<string, object?>(),
        });
    }
}
