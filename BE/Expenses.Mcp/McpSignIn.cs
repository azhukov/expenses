using System.Security.Claims;
using Expenses.Application.Errors;
using Expenses.Application.Services;
using Microsoft.AspNetCore.Authentication;

namespace Expenses.Mcp;

/// <summary>
/// Whom the MCP host acts as (add-users D9). Over stdio the key is the host's own setting, checked
/// once at startup so a missing or unknown key stops it, and again on every tool call so that a key
/// regenerated meanwhile is refused at once. Over HTTP each request carries the key as a bearer
/// credential, refused with 401 before any tool runs. The key itself is never logged or echoed.
/// </summary>
public static class McpSignIn
{
    /// <summary>The setting the stdio host reads its key from, named like <c>EXPENSES_MCP_TRANSPORT</c>.</summary>
    public const string KeySetting = "EXPENSES_MCP_KEY";

    public const string Scheme = "McpKey";

    /// <summary>The claim the HTTP scheme hands the key to the tool filter in. In memory only.</summary>
    internal const string KeyClaim = "mcp_key";

    /// <summary>Establishes the key's user for one tool call, from the request's key or else the host's.</summary>
    /// <exception cref="ExpensesException">Nobody holds the key, or it has been regenerated.</exception>
    public static async Task EstablishCaller(IServiceProvider services, ClaimsPrincipal? caller, CancellationToken cancellationToken)
    {
        string? key = caller?.FindFirst(KeyClaim)?.Value
            ?? services.GetRequiredService<IConfiguration>()[KeySetting];

        var user = await services.GetRequiredService<McpKeyAuthentication>().Resolve(key, cancellationToken)
            ?? throw ExpensesException.For(
                ApplicationErrors.McpKeyInvalid,
                "This MCP key is not valid: it may have been regenerated. Generate a new one in the browser client's settings and give it to the assistant.");

        services.GetRequiredService<McpCurrentUser>().Establish(user);
    }

    /// <summary>
    /// Stops the stdio host before it serves anything when its key is missing or belongs to nobody.
    /// The message names the setting and never the key.
    /// </summary>
    public static async Task RequireKeyAtStartup(this IServiceProvider services, IConfiguration configuration)
    {
        string? key = configuration[KeySetting];

        if (string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException(
                $"No MCP key is configured. Set {KeySetting} to a key generated in the browser client's settings.");
        }

        using var scope = services.CreateScope();

        if (await scope.ServiceProvider.GetRequiredService<McpKeyAuthentication>().Resolve(key) is null)
        {
            throw new InvalidOperationException(
                $"The key in {KeySetting} belongs to no user. It may have been regenerated: generate a new one in the browser client's settings.");
        }
    }

    /// <summary>The bearer scheme the HTTP transport requires on every request.</summary>
    public static IServiceCollection AddMcpKeyAuthentication(this IServiceCollection services)
    {
        services
            .AddAuthentication(Scheme)
            .AddScheme<AuthenticationSchemeOptions, McpKeyAuthenticationHandler>(Scheme, configureOptions: null);
        services.AddAuthorization();

        return services;
    }
}
