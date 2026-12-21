using Microsoft.AspNetCore.Authorization;

namespace Expenses.Api;

/// <summary>
/// The signed-in address belongs to a user (add-users D4). Replaces the configured allowlist: who may
/// use the ledger is now data an administrator changes, not a setting the host is restarted with.
/// </summary>
public sealed class RegisteredUserRequirement : IAuthorizationRequirement;
