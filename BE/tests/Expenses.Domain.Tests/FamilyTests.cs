using Expenses.Domain.Entities;

namespace Expenses.Domain.Tests;

/// <summary>
/// Scenarios from families: "A blank name", "Renaming a family", and the membership a user carries
/// ("Joining a family", "Moving to another family").
/// </summary>
public sealed class FamilyTests
{
    [Fact]
    public void A_family_is_named_without_surrounding_space()
        => Assert.Equal("Home", Family.Create("  Home ").Name);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_name(string name)
    {
        Assert.Equal("name", Assert.Throws<ArgumentException>(() => Family.Create(name)).ParamName);
        Assert.Equal("name", Assert.Throws<ArgumentException>(() => Family.Create("Home").Rename(name)).ParamName);
    }

    [Fact]
    public void Renaming_a_family()
    {
        var family = Family.Create("Hmoe");

        family.Rename(" Home ");

        Assert.Equal("Home", family.Name);
    }

    [Fact]
    public void A_user_joins_moves_and_leaves()
    {
        var user = User.Create("friend@example.com");
        Assert.Null(user.FamilyId);

        user.JoinFamily(3);
        user.JoinFamily(7);
        Assert.Equal(7, user.FamilyId);

        user.LeaveFamily();
        Assert.Null(user.FamilyId);
    }
}
