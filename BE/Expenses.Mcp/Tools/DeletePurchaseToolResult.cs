namespace Expenses.Mcp.Tools;

/// <summary>
/// What deleting a purchase did. The purchase itself is not returned: it no longer exists, and an
/// assistant relaying it would describe something the user can no longer find.
/// </summary>
public sealed record DeletePurchaseToolResult(string Summary, long PurchaseId);
