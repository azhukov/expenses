using Expenses.Application.Dtos;
using Expenses.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace Expenses.Api.Controllers;

/// <summary>The signed-in user's own account and MCP key (add-users D11). HTTP only.</summary>
[ApiController]
[Produces("application/json")]
[Route("me")]
public sealed class MeController : ControllerBase
{
    [HttpGet]
    [EndpointName("ReadMyAccount")]
    public async Task<ActionResult<AccountView>> Read(
        [FromServices] UserService users,
        CancellationToken cancellationToken) => Ok(await users.Me(cancellationToken));

    /// <summary>
    /// A new key for the caller, replacing the previous one at once. The response is the only place
    /// the key ever appears, so nothing between here and the browser may keep a copy (D9).
    /// </summary>
    [HttpPost("mcp-key")]
    [EndpointName("RegenerateMyMcpKey")]
    public async Task<ActionResult<McpKeyView>> RegenerateMcpKey(
        [FromServices] UserService users,
        CancellationToken cancellationToken)
    {
        var key = await users.RegenerateMcpKey(cancellationToken);

        Response.Headers.CacheControl = "no-store";

        return Ok(key);
    }
}
