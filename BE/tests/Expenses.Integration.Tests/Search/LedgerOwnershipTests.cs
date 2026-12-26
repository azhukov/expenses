using Expenses.Application.Dtos;
using Expenses.Application.Interfaces;
using Expenses.Application.Services;
using Expenses.Infrastructure;
using Expenses.Infrastructure.Persistence;
using Expenses.Integration.Tests.Harness;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Expenses.Integration.Tests.Search;

/// <summary>
/// Scenarios from ledger-search, "Expense search sees only the caller's expenses", and from
/// ledger-export, "An export contains only the caller's purchases" (add-users D5, D8). Search is the
/// one place the owner is a predicate in hand-written SQL rather than a parameter the compiler insists
/// on, which is why each path is driven here by real users over the real database. With add-families,
/// also "Searching the family's expenses", which leaves out whoever is outside the family.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class LedgerOwnershipTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTime s_october = new(2026, 10, 10, 9, 0, 0, DateTimeKind.Unspecified);

    private static int s_sequence;

    private readonly SwitchableUser _user = new();

    private string _connection = null!;
    private ServiceProvider _services = null!;
    private int _owner;
    private int _friend;

    public async Task InitializeAsync()
    {
        _connection = await postgres.ProvisionAnother($"ledger_ownership_{Guid.NewGuid():N}"[..30]);
        _services = new ServiceCollection()
            .AddLogging()
            .AddExpensesInfrastructure(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [$"ConnectionStrings:{ExpensesInfrastructure.ConnectionName}"] = _connection,
                    ["Embedding:ModelPath"] = EmbeddingModel.Directory,
                })
                .Build())
            .AddSingleton<ICurrentUser>(_user)
            .BuildServiceProvider();

        await _services.PrepareExpensesDatabase(applyMigrations: true);

        _owner = TestUsers.First;
        _friend = await Scalar<int>("INSERT INTO users (email, is_admin) VALUES ('friend@example.com', false) RETURNING id");
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        NpgsqlConnection.ClearPool(new NpgsqlConnection(_connection));
    }

    [Fact]
    public async Task Another_users_line_is_not_found()
    {
        await Record(_owner, "KAFA BARCAFFE 200G", 3.20m);
        await Record(_friend, "HLJEB BIJELI 500G", 0.90m);
        await Refresh();

        var friendSees = await As(_friend, search => search.SearchGroups("coffee", null, null));
        var ownerSees = await As(_owner, search => search.SearchGroups("coffee", null, null));

        Assert.DoesNotContain(friendSees, group => group.Description == "KAFA BARCAFFE 200G");

        // The control: the same search finds it for its owner.
        Assert.Contains(ownerSees, group => group.Description == "KAFA BARCAFFE 200G");
    }

    [Fact]
    public async Task A_shared_description_counts_only_the_callers_lines()
    {
        for (int i = 0; i < 4; i++)
        {
            await Record(_owner, "HLJEB", 1.00m + i);
        }

        long friends = await Record(_friend, "HLJEB", 0.95m);
        await Refresh();

        var group = Assert.Single(
            await As(_friend, search => search.SearchGroups("hljeb", null, null)),
            group => group.Description == "HLJEB");
        var lines = await As(_friend, search => search.Lines(["HLJEB"], null, null));

        Assert.Equal(1, group.LineCount);
        Assert.Equal(0.95m, group.Total);
        Assert.Equal([friends], lines.Select(line => line.PurchaseId));
    }

    [Fact]
    public async Task Exporting_everything_as_one_of_two_users()
    {
        long owners = await Record(_owner, "OWNER LINE", 5.00m);
        long friends = await Record(_friend, "FRIEND LINE", 6.00m);

        _user.Id = _friend;
        using var scope = _services.CreateScope();
        var exported = await scope.ServiceProvider.GetRequiredService<PurchaseService>().Export();

        Assert.Contains(exported, line => line.PurchaseId == friends);
        Assert.DoesNotContain(exported, line => line.PurchaseId == owners);
    }

    [Fact]
    public async Task Searching_the_familys_expenses()
    {
        int partner = await Scalar<int>("INSERT INTO users (email, is_admin) VALUES ('partner@example.com', false) RETURNING id");
        int family = await Scalar<int>("INSERT INTO families (name) VALUES ('Home') RETURNING id");
        await Scalar<int>($"UPDATE users SET family_id = {family} WHERE id IN ({_owner}, {partner}) RETURNING id");
        long owners = await Record(_owner, "HLJEB", 1.00m);
        long partners = await Record(partner, "HLJEB", 2.00m);
        long friends = await Record(_friend, "HLJEB", 4.00m);
        await Refresh();

        _user.FamilyId = family;
        var group = Assert.Single(
            await As(partner, search => search.SearchGroups("hljeb", scope: LedgerScope.Family)),
            group => group.Description == "HLJEB");
        var lines = await As(partner, search => search.Lines(["HLJEB"], scope: LedgerScope.Family));
        var own = await As(partner, search => search.Lines(["HLJEB"]));

        Assert.Equal(2, group.LineCount);
        Assert.Equal(3.00m, group.Total);
        Assert.Equal([owners, partners], lines.Select(line => line.PurchaseId));
        Assert.Equal([false, true], lines.Select(line => line.IsMine));
        Assert.Equal("user-" + partner + "@example.com", lines[1].RecordedBy);
        Assert.Equal([partners], own.Select(line => line.PurchaseId));

        _user.FamilyId = null;
        var alone = await As(_friend, search => search.Lines(["HLJEB"], scope: LedgerScope.Family));
        Assert.Equal([friends], alone.Select(line => line.PurchaseId));
    }

    private async Task<long> Record(int userId, string description, decimal amount)
    {
        _user.Id = userId;
        using var scope = _services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<PurchaseService>().Record(
            s_october.AddSeconds(Interlocked.Increment(ref s_sequence)),
            amount,
            [new ExpenseCommand(description, amount, UnitCode: "PCS")]);

        return result.Purchase.Id;
    }

    private async Task<T> As<T>(int userId, Func<ExpenseSearchService, Task<T>> search)
    {
        _user.Id = userId;
        using var scope = _services.CreateScope();
        return await search(scope.ServiceProvider.GetRequiredService<ExpenseSearchService>());
    }

    private async Task Refresh()
    {
        using var scope = _services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISearchIndex>().Refresh();
    }

    private async Task<T> Scalar<T>(string sql)
    {
        await using var open = new NpgsqlConnection(_connection);
        await open.OpenAsync();
        await using var command = new NpgsqlCommand(sql, open);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>Whom the use cases act as, switched between the two users as the test goes.</summary>
    private sealed class SwitchableUser : ICurrentUser
    {
        public int Id { get; set; } = TestUsers.First;

        public string Email => $"user-{Id}@example.com";

        public bool IsAdmin => Id == TestUsers.First;

        public int? FamilyId { get; set; }
    }
}
