namespace Expenses.Infrastructure.Persistence;

/// <summary>
/// The first administrator before anyone has claimed it (add-users D2). The <c>AddUsers</c> migration
/// creates a user under this address and gives it every purchase that already exists; startup then
/// writes the configured bootstrap address over it. While a user holds this address the ledger is
/// unclaimed. <c>.invalid</c> is reserved by RFC 2606, so no Google account can ever sign in as it.
/// </summary>
internal static class BootstrapAdministrator
{
    public const string Placeholder = "bootstrap@unclaimed.invalid";
}
