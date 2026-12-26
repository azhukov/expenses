using Expenses.Application.Dtos;
using Expenses.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace Expenses.Api.Controllers;

/// <summary>
/// Who may use the ledger, managed by administrators (add-users D11). HTTP only: no MCP tool manages
/// users. Whether the caller is an administrator is the use case's rule, not an attribute here.
/// </summary>
[ApiController]
[Produces("application/json")]
[Route("users")]
public sealed class UsersController : ControllerBase
{
    [HttpGet]
    [EndpointName("ListUsers")]
    public async Task<ActionResult<IReadOnlyList<UserView>>> List(
        [FromServices] UserService users,
        CancellationToken cancellationToken) => Ok(await users.List(cancellationToken));

    [HttpPost]
    [EndpointName("AddUser")]
    public async Task<ActionResult<UserView>> Add(
        [FromBody] AddUserRequest request,
        [FromServices] UserService users,
        CancellationToken cancellationToken)
    {
        var user = await users.Add(request.Email, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, user);
    }

    [HttpPut("{id:int}/admin")]
    [EndpointName("SetAdministrator")]
    public async Task<ActionResult<UserView>> SetAdministrator(
        int id,
        [FromBody] SetAdministratorRequest request,
        [FromServices] UserService users,
        CancellationToken cancellationToken) => Ok(await users.SetAdministrator(id, request.IsAdmin, cancellationToken));

    /// <summary>Puts a user in a family, or takes them out of theirs when none is named.</summary>
    [HttpPut("{id:int}/family")]
    [EndpointName("SetFamily")]
    public async Task<ActionResult<UserView>> SetFamily(
        int id,
        [FromBody] SetFamilyRequest request,
        [FromServices] UserService users,
        CancellationToken cancellationToken) => Ok(await users.SetFamily(id, request.FamilyId, cancellationToken));

    [HttpDelete("{id:int}")]
    [EndpointName("DeleteUser")]
    public async Task<IActionResult> Delete(
        int id,
        [FromServices] UserService users,
        CancellationToken cancellationToken)
    {
        await users.Delete(id, cancellationToken);

        return NoContent();
    }
}
