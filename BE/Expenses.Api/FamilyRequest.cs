namespace Expenses.Api;

/// <summary>
/// The name of a family being created or renamed. Nullable so that a missing name reaches the use case
/// and is refused there with its own code, rather than by model binding.
/// </summary>
public sealed record FamilyRequest(string? Name);
