namespace Expenses.Api;

/// <summary>
/// The validated <c>Authentication</c> section: whether sign-in is required, which Google client a
/// token must have been issued for, and who claims the first administrator (add-google-sign-in D3,
/// add-users D2). Who may use the ledger is no longer a setting: it is the users table.
/// </summary>
/// <param name="Required">False only for a Development host that switched sign-in off.</param>
/// <param name="ClientId">The OAuth client ID a token's audience must name. Empty when not required.</param>
/// <param name="BootstrapAdmin">
/// The address that claims the first administrator, or null when none is configured. Read whether or
/// not sign-in is required, since even a Development host without sign-in acts as that user
/// (add-users D2, D4). Whether it is needed depends on the database, so it is not required here.
/// </param>
public sealed record SignInSettings(
    bool Required,
    string ClientId,
    string? BootstrapAdmin = null);
