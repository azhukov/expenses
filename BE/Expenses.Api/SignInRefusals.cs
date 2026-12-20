using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace Expenses.Api;

/// <summary>
/// Writes the two sign-in refusals in the interface's one error shape (add-google-sign-in D2), so
/// the client tells "sign in again" from "this account may not use the ledger" by code, as it does
/// every other failure.
/// </summary>
/// <remarks>
/// Why a token was rejected is logged and never returned: a stranger probing the API learns nothing
/// from the answer, and the operator, who has the logs, learns everything.
/// </remarks>
public sealed class SignInRefusals(ILogger<SignInRefusals> logger) : IAuthorizationMiddlewareResultHandler
{
    public const string UnauthenticatedCode = "auth.unauthenticated";

    public const string ForbiddenCode = "auth.forbidden";

    private readonly AuthorizationMiddlewareResultHandler _default = new();

    /// <summary>
    /// The 401: no token, or one this host does not accept. The challenge header is the bare scheme,
    /// because the default one would name the check that failed.
    /// </summary>
    public static async Task WriteUnauthenticated(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.Headers.WWWAuthenticate = "Bearer";

        await context.Response.WriteAsJsonAsync(new ErrorResponse(
            UnauthenticatedCode,
            "Sign in to use the ledger.",
            new Dictionary<string, object?>()));
    }

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (!authorizeResult.Forbidden)
        {
            await _default.HandleAsync(next, context, policy, authorizeResult);
            return;
        }

        // The address and subject are what the operator needs to put this account on the list, if it
        // belongs there.
        logger.LogInformation(
            "Refused {Method} {Path}: {Email} (subject {Subject}) is not an allowed address.",
            context.Request.Method,
            context.Request.Path,
            context.User.FindFirst("email")?.Value,
            context.User.FindFirst("sub")?.Value);

        context.Response.StatusCode = StatusCodes.Status403Forbidden;

        await context.Response.WriteAsJsonAsync(new ErrorResponse(
            ForbiddenCode,
            "This Google account may not use the ledger.",
            new Dictionary<string, object?>()));
    }
}
