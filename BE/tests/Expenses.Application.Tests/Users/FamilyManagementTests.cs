using Expenses.Application.Errors;
using Expenses.Application.Services;
using Expenses.Application.Tests.Fakes;
using Expenses.Domain.Entities;

namespace Expenses.Application.Tests.Users;

/// <summary>
/// Scenarios from families, "Administrators manage families" and "A user belongs to at most one
/// family", and from user-accounts: "A new user has no family" and "Reading one's own family".
/// </summary>
public sealed class FamilyManagementTests
{
    private readonly InMemoryLedger _ledger = new();

    private FamilyService Families => new(_ledger, _ledger, _ledger, _ledger);

    private UserService Users => new(_ledger, _ledger, _ledger, _ledger, _ledger);

    [Fact]
    public async Task Creating_a_family()
    {
        await Families.Create(" Home ");

        var family = Assert.Single(await Families.List());
        Assert.Equal("Home", family.Name);
        Assert.Equal(0, family.MemberCount);
    }

    [Fact]
    public async Task A_name_already_in_use()
    {
        await Families.Create("Home");

        await AssertRefused(ApplicationErrors.FamilyExists, () => Families.Create("home"));

        Assert.Single(await Families.List());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task A_blank_name(string? name)
    {
        var error = await AssertRefused(ApplicationErrors.FamilyNameRequired, () => Families.Create(name));

        Assert.Contains("name", error.Fields.Keys);
    }

    [Fact]
    public async Task Renaming_a_family()
    {
        var family = await Families.Create("Hmoe");
        await Users.SetFamily(_ledger.Given(User.Create("a@example.com")).Id, family.Id);
        await Users.SetFamily(_ledger.Given(User.Create("b@example.com")).Id, family.Id);

        await Families.Rename(family.Id, "Home");

        var renamed = Assert.Single(await Families.List());
        Assert.Equal("Home", renamed.Name);
        Assert.Equal(2, renamed.MemberCount);
    }

    [Fact]
    public async Task Renaming_to_a_name_already_in_use()
    {
        await Families.Create("Home");
        var parents = await Families.Create("Parents");

        await AssertRefused(ApplicationErrors.FamilyExists, () => Families.Rename(parents.Id, "home"));

        Assert.Equal(["Home", "Parents"], (await Families.List()).Select(family => family.Name));
    }

    [Fact]
    public async Task Changing_only_the_letter_case()
    {
        var family = await Families.Create("home");

        Assert.Equal("Home", (await Families.Rename(family.Id, "Home")).Name);
    }

    [Fact]
    public async Task Deleting_a_family_with_members()
    {
        var family = await Families.Create("Home");
        var member = _ledger.Given(User.Create("friend@example.com"));
        await Users.SetFamily(member.Id, family.Id);

        await AssertRefused(ApplicationErrors.FamilyHasMembers, () => Families.Delete(family.Id));

        Assert.Equal(family.Id, member.FamilyId);
        Assert.Single(await Families.List());
    }

    [Fact]
    public async Task Deleting_an_empty_family()
    {
        var family = await Families.Create("Home");

        await Families.Delete(family.Id);

        Assert.Empty(await Families.List());
    }

    [Fact]
    public async Task A_family_that_does_not_exist()
    {
        var home = await Families.Create("Home");
        var friend = _ledger.Given(User.Create("friend@example.com"));
        await Users.SetFamily(friend.Id, home.Id);

        await AssertRefused(ApplicationErrors.FamilyNotFound, () => Users.SetFamily(friend.Id, 987));
        await AssertRefused(ApplicationErrors.FamilyNotFound, () => Families.Rename(987, "Other"));
        await AssertRefused(ApplicationErrors.FamilyNotFound, () => Families.Delete(987));

        Assert.Equal(home.Id, friend.FamilyId);
    }

    [Fact]
    public async Task A_user_who_is_not_an_administrator_is_refused()
    {
        var family = await Families.Create("Home");
        _ledger.CurrentUserIsAdmin = false;

        Func<Task>[] requests =
        [
            () => Families.List(),
            () => Families.Create("Other"),
            () => Families.Rename(family.Id, "Other"),
            () => Families.Delete(family.Id),
            () => Users.SetFamily(1, family.Id),
        ];

        foreach (var request in requests)
        {
            var error = await AssertRefused(ApplicationErrors.NotAdministrator, request);
            Assert.DoesNotContain("Home", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Joining_a_family()
    {
        var family = await Families.Create("Home");
        var friend = _ledger.Given(User.Create("friend@example.com"));

        var joined = await Users.SetFamily(friend.Id, family.Id);

        Assert.Equal((family.Id, "Home"), (joined.Family?.Id, joined.Family?.Name));
        Assert.Equal("Home", (await Users.List()).Single(user => user.Id == friend.Id).Family?.Name);
    }

    [Fact]
    public async Task Moving_to_another_family()
    {
        var home = await Families.Create("Home");
        var parents = await Families.Create("Parents");
        var friend = _ledger.Given(User.Create("friend@example.com"));
        await Users.SetFamily(friend.Id, home.Id);

        Assert.Equal("Parents", (await Users.SetFamily(friend.Id, parents.Id)).Family?.Name);
        Assert.Equal([0, 1], (await Families.List()).Select(family => family.MemberCount));

        Assert.Null((await Users.SetFamily(friend.Id, null)).Family);
        Assert.Equal([0, 0], (await Families.List()).Select(family => family.MemberCount));
    }

    [Fact]
    public async Task A_new_user_has_no_family()
        => Assert.Null((await Users.Add("friend@example.com")).Family);

    [Fact]
    public async Task Reading_ones_own_family()
    {
        var family = await Families.Create("Home");
        await Users.SetFamily(1, family.Id);
        _ledger.CurrentUserIsAdmin = false;

        Assert.Equal("Home", (await Users.Me()).Family?.Name);
    }

    private static async Task<ApplicationError> AssertRefused(string code, Func<Task> request)
    {
        var error = await Assert.ThrowsAsync<ExpensesException>(request);
        Assert.Equal(code, error.Error.Code);
        return error.Error;
    }
}
