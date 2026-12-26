using Expenses.Application.Dtos;
using Expenses.Application.Services;
using Expenses.Domain.Entities;
using Microsoft.AspNetCore.Mvc;

namespace Expenses.Api.Controllers;

/// <summary>
/// The HTTP front door for purchases. Every action binds a request, calls one use case, and shapes
/// the result: no rule lives here, because the same rule would then have to live in the MCP
/// adapter too (D1).
/// </summary>
[ApiController]
[Produces("application/json")]
[Route("purchases")]
public sealed class PurchasesController : ControllerBase
{
    /// <summary>Records a purchase and its expense lines, absorbing a repeated submission.</summary>
    [HttpPost]
    [EndpointName("RecordPurchase")]
    public async Task<ActionResult<RecordPurchaseResponse>> Record(
        RecordPurchaseRequest request,
        [FromServices] PurchaseService purchases,
        CancellationToken cancellationToken)
    {
        RequestGuards.RejectDiscountPercentage(request.Expenses);

        var result = await purchases.Record(
            request.OccurredAt,
            request.Amount,
            [.. request.Expenses.Select(expense => expense.ToCommand())],
            request.Merchant?.ToCommand(),
            request.Capture?.ToCommand(),
            request.NotDuplicateOf,
            cancellationToken);

        var response = RecordPurchaseResponse.Of(result);

        // 201 for a new purchase, 200 for one that was already recorded — the same success,
        // told apart without an error an assistant would try to route around (D3).
        return result.AlreadyRecorded
            ? Ok(response)
            : Created($"/purchases/{response.Id}", response);
    }

    /// <summary>Returns one purchase with its expenses, merchant and derived saving.</summary>
    [HttpGet("{id:long}")]
    [EndpointName("GetPurchase")]
    public async Task<ActionResult<PurchaseView>> Get(
        long id,
        [FromServices] PurchaseService purchases,
        CancellationToken cancellationToken) => Ok(await purchases.Get(id, cancellationToken));

    /// <summary>
    /// Lists purchases in an occurrence date range, most recent first. A <c>state</c> keeps only
    /// purchases in that extraction state, across every date unless a range is also given. A
    /// <c>scope</c> of <c>family</c> lists every member's; without one, only the caller's.
    /// </summary>
    [HttpGet]
    [EndpointName("ListPurchases")]
    public async Task<ActionResult<IReadOnlyList<PurchaseView>>> List(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] int? skip,
        [FromQuery] int? take,
        [FromQuery] Purchase.ExtractionState? state,
        [FromQuery] LedgerScope? scope,
        [FromServices] PurchaseService purchases,
        CancellationToken cancellationToken) => Ok(await purchases.List(from, to, skip ?? 0, take, state, scope ?? LedgerScope.Mine, cancellationToken));

    /// <summary>
    /// Revises a purchase as a whole: occurrence, amount, merchant and lines are replaced together.
    /// The receipt and fiscal identity are kept (D1 of add-purchase-review-and-edit).
    /// </summary>
    [HttpPut("{id:long}")]
    [EndpointName("UpdatePurchase")]
    public async Task<ActionResult<PurchaseView>> Update(
        long id,
        UpdatePurchaseRequest request,
        [FromServices] PurchaseService purchases,
        CancellationToken cancellationToken)
    {
        RequestGuards.RejectDiscountPercentage(request.Expenses);

        return Ok(await purchases.Update(
            id,
            request.OccurredAt,
            request.Amount,
            [.. request.Expenses.Select(expense => expense.ToCommand())],
            request.Merchant?.ToCommand(),
            request.NotDuplicateOf,
            cancellationToken));
    }

    /// <summary>Deletes one purchase. A repeat finds nothing to delete and says so with a 404.</summary>
    [HttpDelete("{id:long}")]
    [EndpointName("DeletePurchase")]
    public async Task<IActionResult> Delete(
        long id,
        [FromServices] PurchaseService purchases,
        CancellationToken cancellationToken)
    {
        await purchases.Delete(id, cancellationToken);

        return NoContent();
    }

    /// <summary>Accepts a purchase that needs review as it stands, moving it to Reviewed.</summary>
    [HttpPost("{id:long}/reviewed")]
    [EndpointName("MarkPurchaseReviewed")]
    public async Task<ActionResult<PurchaseView>> MarkReviewed(
        long id,
        [FromServices] PurchaseService purchases,
        CancellationToken cancellationToken) => Ok(await purchases.MarkReviewed(id, cancellationToken));

    /// <summary>
    /// The ledger as a CSV file, for every purchase or an inclusive date range (D4 of add-csv-export).
    /// HTTP-only: an assistant reads the same rows through the listing. The body is built whole
    /// before anything is sent, so an inverted range still leaves as the standard JSON error. The CSV
    /// is described as the success response rather than declared with <c>[Produces]</c>, which would
    /// force a binding failure to be negotiated as CSV and refused with 406 instead of reported. A
    /// <c>scope</c> of <c>family</c> exports every member's, with who recorded each line.
    /// </summary>
    [HttpGet("export")]
    [EndpointName("ExportPurchases")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "text/csv")]
    public async Task<IActionResult> Export(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] LedgerScope? scope,
        [FromServices] PurchaseService purchases,
        CancellationToken cancellationToken)
    {
        var covered = scope ?? LedgerScope.Mine;
        var lines = await purchases.Export(from, to, covered, cancellationToken);

        return File(LedgerCsv.Write(lines, covered), "text/csv; charset=utf-8", ExportFileName(from, to, covered));
    }

    /// <summary>How many purchases the ledger holds, across every date.</summary>
    [HttpGet("count")]
    [EndpointName("CountPurchases")]
    public async Task<ActionResult<PurchaseCountResponse>> Count(
        [FromServices] PurchaseService purchases,
        CancellationToken cancellationToken) => Ok(new PurchaseCountResponse(await purchases.Count(cancellationToken)));

    /// <summary>
    /// Deletes every purchase, provided the caller states how many it expects to delete and the
    /// ledger still holds exactly that many. HTTP-only on purpose: no MCP tool clears the ledger
    /// (D5 of add-clear-all-expenses). The expected count is a query parameter because DELETE bodies
    /// are dropped by too many intermediaries, and it is bound as nullable so that a missing one is
    /// refused by the use case, in its own words, rather than by model binding.
    /// </summary>
    [HttpDelete]
    [EndpointName("ClearPurchases")]
    public async Task<ActionResult<ClearLedgerResponse>> Clear(
        [FromQuery] int? expectedCount,
        [FromServices] PurchaseService purchases,
        [FromServices] ILogger<PurchasesController> logger,
        CancellationToken cancellationToken)
    {
        var result = await purchases.ClearAll(expectedCount, cancellationToken);

        foreach (string storageKey in result.ReceiptFilesNotRemoved)
        {
            // Unreferenced and safe to discard; logged because the Application ring cannot log.
            logger.LogWarning(
                "Cleared the ledger but could not delete the receipt file {StorageKey}; it is unreferenced and safe to remove.",
                storageKey);
        }

        return Ok(new ClearLedgerResponse(result.Deleted));
    }

    /// <summary>
    /// Named for the range, and for the family where it covers one, so that two downloads do not
    /// overwrite each other. A presentation detail
    /// of HTTP rather than a ledger rule, which is why it is here.
    /// </summary>
    private static string ExportFileName(DateOnly? from, DateOnly? to, LedgerScope scope)
    {
        string kind = scope is LedgerScope.Family ? "family-expenses" : "expenses";

        return from is null && to is null
            ? $"{kind}-all.csv"
            : $"{kind}-{Bound(from, "earliest")}-to-{Bound(to, "latest")}.csv";
    }

    private static string Bound(DateOnly? date, string open)
        => date?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? open;
}
