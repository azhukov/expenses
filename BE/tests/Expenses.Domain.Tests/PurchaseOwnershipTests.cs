using Expenses.Domain.Entities;

namespace Expenses.Domain.Tests;

/// <summary>
/// Scenarios from purchase-recording, "A purchase belongs to the user who recorded it": the owner is
/// set when the purchase is recorded and a revision does not change it (add-users D3).
/// </summary>
public sealed class PurchaseOwnershipTests
{
    private static readonly DateTime s_occurred = new(2026, 8, 19, 14, 3, 0, DateTimeKind.Unspecified);

    [Fact]
    public void Recording_assigns_the_owner()
    {
        var purchase = Purchase.Record(7, s_occurred, 12.40m, [Expense.Record("Lunch", amount: 12.40m)]);

        Assert.Equal(7, purchase.UserId);
    }

    [Fact]
    public void Recording_by_date_assigns_the_owner()
    {
        var purchase = Purchase.Record(7, new DateOnly(2026, 8, 19), 2.90m, [Expense.Record("Bread", amount: 2.90m)]);

        Assert.Equal(7, purchase.UserId);
    }

    [Fact]
    public void A_revision_keeps_the_owner()
    {
        var purchase = Purchase.Record(7, s_occurred, 12.40m, [Expense.Record("Lunch", amount: 12.40m)]);

        purchase.Revise(s_occurred.AddHours(1), 13.10m, [Expense.Record("Dinner", amount: 13.10m)]);

        Assert.Equal(7, purchase.UserId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_purchase_without_an_owner_is_refused(int userId)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(
            () => Purchase.Record(userId, s_occurred, 12.40m, [Expense.Record("Lunch", amount: 12.40m)]));

        Assert.Equal("userId", error.ParamName);
    }
}
