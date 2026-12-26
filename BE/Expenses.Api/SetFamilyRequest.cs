namespace Expenses.Api;

/// <summary>The family a user should be in, or null for none.</summary>
public sealed record SetFamilyRequest(int? FamilyId);
