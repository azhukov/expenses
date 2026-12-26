using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;

namespace Expenses.Api;

/// <summary>
/// Whom an HTTP request acts as (add-users D4). Established once per request, before any controller
/// runs: by <see cref="RegisteredUserHandler"/> from the signed-in address when sign-in is required,
/// or by <see cref="SignIn.UseExpensesSignIn"/> as the first administrator when it is switched off in
/// Development. Nothing is cached beyond the request, so adding or deleting a user takes effect on
/// the next one.
/// </summary>
public sealed class ApiCurrentUser : ICurrentUser
{
    private User? _user;

    public int Id => Established.Id;

    public string Email => Established.Email;

    public bool IsAdmin => Established.IsAdmin;

    public int? FamilyId => Established.FamilyId;

    private User Established => _user
        ?? throw new InvalidOperationException("No user has been established for this request.");

    public void Establish(User user) => _user = user;
}
