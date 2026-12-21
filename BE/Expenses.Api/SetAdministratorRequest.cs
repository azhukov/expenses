namespace Expenses.Api;

/// <summary>Whether the user should be an administrator.</summary>
public sealed record SetAdministratorRequest(bool IsAdmin);
