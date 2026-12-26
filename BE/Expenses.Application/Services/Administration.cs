using Expenses.Application.Errors;
using Expenses.Application.Interfaces;

namespace Expenses.Application.Services;

internal static class Administration
{
    /// <summary>
    /// Refuses a caller who is not an administrator, saying nothing about what exists. Asked by the use
    /// cases rather than by an adapter's policy, so that no front door can offer them without it (D1).
    /// </summary>
    public static void Require(ICurrentUser currentUser, string message)
    {
        if (!currentUser.IsAdmin)
        {
            throw ExpensesException.For(ApplicationErrors.NotAdministrator, message);
        }
    }
}
