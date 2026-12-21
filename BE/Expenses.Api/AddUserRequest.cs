namespace Expenses.Api;

/// <summary>
/// An address to admit. Nullable so that a missing address reaches the use case and is refused there
/// with its own code, rather than by model binding.
/// </summary>
public sealed record AddUserRequest(string? Email);
