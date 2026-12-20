namespace Expenses.Api;

/// <summary>
/// The validated <c>Authentication</c> section: whether sign-in is required, which Google client a
/// token must have been issued for, and which addresses may use the ledger (add-google-sign-in D3).
/// </summary>
/// <param name="Required">False only for a Development host that switched sign-in off.</param>
/// <param name="ClientId">The OAuth client ID a token's audience must name. Empty when not required.</param>
/// <param name="AllowedEmails">The addresses allowed in, as configured. Compared without regard to case.</param>
public sealed record SignInSettings(bool Required, string ClientId, IReadOnlyList<string> AllowedEmails);
