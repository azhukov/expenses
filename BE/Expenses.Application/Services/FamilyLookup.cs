using Expenses.Application.Errors;
using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;

namespace Expenses.Application.Services;

internal static class FamilyLookup
{
    public static async Task<Family> Require(
        this IFamilyRepository families,
        int id,
        CancellationToken cancellationToken)
        => await families.FindById(id, cancellationToken)
        ?? throw ExpensesException.For(
            ApplicationErrors.FamilyNotFound,
            $"There is no family with identifier {id}.",
            ("id", id));
}
