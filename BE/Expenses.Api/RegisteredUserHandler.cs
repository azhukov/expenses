using Expenses.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;

namespace Expenses.Api;

/// <summary>
/// Looks the token's address up among the users and, when it is there, establishes that user for the
/// rest of the request (add-users D4). One indexed query per request; nothing is cached across
/// requests, so a user added or deleted is admitted or refused from the next request on. An address
/// that is no user leaves the requirement unmet, which the fallback policy answers with the 403
/// <see cref="SignInRefusals"/> writes.
/// </summary>
public sealed class RegisteredUserHandler(IUserRepository users, ApiCurrentUser currentUser)
    : AuthorizationHandler<RegisteredUserRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        RegisteredUserRequirement requirement)
    {
        if (context.User.FindFirst("email")?.Value is not { Length: > 0 } email)
        {
            return;
        }

        // Every address is stored lower-cased, so Google's spelling of it is folded the same way.
        if (await users.FindByEmail(email.ToLowerInvariant()) is { } user)
        {
            currentUser.Establish(user);
            context.Succeed(requirement);
        }
    }
}
