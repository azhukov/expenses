using Expenses.Application.Dtos;
using Expenses.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace Expenses.Api.Controllers;

/// <summary>
/// Families, managed by administrators (add-families D10). HTTP only: no MCP tool manages families.
/// Putting a user in one is on <see cref="UsersController"/>, since it changes the user.
/// </summary>
[ApiController]
[Produces("application/json")]
[Route("families")]
public sealed class FamiliesController : ControllerBase
{
    [HttpGet]
    [EndpointName("ListFamilies")]
    public async Task<ActionResult<IReadOnlyList<FamilyView>>> List(
        [FromServices] FamilyService families,
        CancellationToken cancellationToken) => Ok(await families.List(cancellationToken));

    [HttpPost]
    [EndpointName("CreateFamily")]
    public async Task<ActionResult<FamilyView>> Create(
        [FromBody] FamilyRequest request,
        [FromServices] FamilyService families,
        CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await families.Create(request.Name, cancellationToken));

    [HttpPut("{id:int}")]
    [EndpointName("RenameFamily")]
    public async Task<ActionResult<FamilyView>> Rename(
        int id,
        [FromBody] FamilyRequest request,
        [FromServices] FamilyService families,
        CancellationToken cancellationToken) => Ok(await families.Rename(id, request.Name, cancellationToken));

    [HttpDelete("{id:int}")]
    [EndpointName("DeleteFamily")]
    public async Task<IActionResult> Delete(
        int id,
        [FromServices] FamilyService families,
        CancellationToken cancellationToken)
    {
        await families.Delete(id, cancellationToken);

        return NoContent();
    }
}
