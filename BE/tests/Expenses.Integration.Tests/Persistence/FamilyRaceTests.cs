using Expenses.Application.Dtos;
using Expenses.Application.Errors;
using Expenses.Application.Interfaces;
using Expenses.Application.Services;
using Expenses.Domain.Entities;
using Expenses.Infrastructure;
using Expenses.Integration.Tests.Harness;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Expenses.Integration.Tests.Persistence;

/// <summary>
/// purchase-recording, "Both members confirm at the same time" (add-families D8), over the real
/// database. Each save is held until the other request has made its checks too, or until it is plain
/// that the other is being kept waiting, so the check and the write interleave every time rather than
/// when the machine happens to allow it.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class FamilyRaceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly TimeSpan s_patience = TimeSpan.FromMilliseconds(400);

    private static readonly DateTime s_at = new(2026, 8, 29, 14, 59, 22, DateTimeKind.Unspecified);

    private SeparateLedger _ledger = null!;
    private Rendezvous _meeting = null!;
    private ServiceProvider _owner = null!;
    private ServiceProvider _friend = null!;

    public async Task InitializeAsync()
    {
        _ledger = await SeparateLedger.Open(postgres, "family_race");
        string owner = await _ledger.NewUser("owner");
        string friend = await _ledger.NewUser("friend");
        int family = await _ledger.Family(owner, friend);
        _meeting = new Rendezvous();
        _owner = Services(new Member(await _ledger.UserId(owner), owner, family));
        _friend = Services(new Member(await _ledger.UserId(friend), friend, family));
    }

    public async Task DisposeAsync()
    {
        await _owner.DisposeAsync();
        await _friend.DisposeAsync();
        await _ledger.DisposeAsync();
    }

    [Fact]
    public async Task Both_members_confirm_at_the_same_time()
    {
        var capture = new CapturedReceiptCommand(
            TempKey: null,
            Purchase.ExtractionState.Extracted,
            FiscalSource: FiscalInvoice.FiscalSource.RetrievedFromService,
            FiscalPayload: $"https://mapr.tax.gov.me/ic/#/verify?iic={Guid.NewGuid():N}&tin=02365928");

        // Different amounts, so that only the invoice says they are the same receipt.
        var outcomes = await Task.WhenAll(
            Attempt(_owner, purchases => purchases.Record(s_at, 8.48m, Lines(8.48m), capture: capture)),
            Attempt(_friend, purchases => purchases.Record(s_at.AddHours(1), 8.50m, Lines(8.50m), capture: capture)));

        await AssertOneWon(outcomes, ApplicationErrors.PurchaseInvoiceAlreadyRecorded);
    }

    [Fact]
    public async Task Both_members_record_the_same_time_and_amount_at_once()
    {
        var outcomes = await Task.WhenAll(
            Attempt(_owner, purchases => purchases.Record(s_at, 2.90m, Lines(2.90m))),
            Attempt(_friend, purchases => purchases.Record(s_at, 2.90m, Lines(2.90m))));

        await AssertOneWon(outcomes, ApplicationErrors.PurchasePossibleDuplicate);
    }

    [Fact]
    public async Task One_revises_onto_what_the_other_records_at_once()
    {
        using var client = _ledger.Client(_friend.GetRequiredService<ICurrentUser>().Email);
        long id = await SeparateLedger.Record(client, s_at.AddDays(1), 5.00m);

        var outcomes = await Task.WhenAll(
            Attempt(_owner, purchases => purchases.Record(s_at, 5.00m, Lines(5.00m))),
            Attempt(_friend, purchases => purchases.Update(id, s_at, 5.00m, Lines(5.00m))));

        Assert.Equal(ApplicationErrors.PurchasePossibleDuplicate, Assert.Single(outcomes.OfType<ApplicationError>()).Code);
        Assert.Equal(1, await Stored($"p.occurred_at = '{s_at:yyyy-MM-dd HH:mm:ss}'"));
    }

    private static ExpenseCommand[] Lines(decimal amount) => [new("Line", amount, UnitCode: "PCS")];

    /// <summary>One purchase exists, and whoever lost was told which.</summary>
    private async Task AssertOneWon(ApplicationError?[] outcomes, string code)
    {
        var refused = Assert.Single(outcomes.OfType<ApplicationError>());
        Assert.Equal(code, refused.Code);
        Assert.Equal(1, await Stored("true"));
        Assert.Equal(
            await _ledger.Scalar<long>($"SELECT max(p.id) FROM purchases p WHERE {Ours}"),
            refused.Fields["purchaseId"]);
    }

    private string Ours => $"p.user_id IN ({((Member)_owner.GetRequiredService<ICurrentUser>()).Id}, {((Member)_friend.GetRequiredService<ICurrentUser>()).Id})";

    private async Task<int> Stored(string condition)
        => await _ledger.Scalar<int>($"SELECT count(*)::int FROM purchases p WHERE {Ours} AND {condition}");

    /// <summary>Runs one request as a host would, in a scope of its own; its refusal, or null where it succeeded.</summary>
    private static Task<ApplicationError?> Attempt(ServiceProvider services, Func<PurchaseService, Task> request)
        => Task.Run(async () =>
        {
            using var scope = services.CreateScope();

            try
            {
                await request(scope.ServiceProvider.GetRequiredService<PurchaseService>());
                return null;
            }
            catch (ExpensesException refusal)
            {
                return refusal.Error;
            }
        });

    private ServiceProvider Services(Member member)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddExpensesInfrastructure(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [$"ConnectionStrings:{ExpensesInfrastructure.ConnectionName}"] = _ledger.ConnectionString,
                })
                .Build())
            .AddSingleton<ICurrentUser>(member);

        var real = services.Last(service => service.ServiceType == typeof(IUnitOfWork)).ImplementationType!;
        services.AddScoped<IUnitOfWork>(provider => new HeldUnitOfWork(
            (IUnitOfWork)ActivatorUtilities.CreateInstance(provider, real),
            _meeting));

        return services.BuildServiceProvider();
    }

    private sealed record Member(int Id, string Email, int? FamilyId) : ICurrentUser
    {
        public bool IsAdmin => false;
    }

    /// <summary>Lets two requests past together, or one alone once the other has had time to arrive.</summary>
    private sealed class Rendezvous
    {
        private readonly TaskCompletionSource _both = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _arrived;

        public async Task Meet()
        {
            if (Interlocked.Increment(ref _arrived) == 2)
            {
                _both.TrySetResult();
            }

            await Task.WhenAny(_both.Task, Task.Delay(s_patience));
        }
    }

    private sealed class HeldUnitOfWork(IUnitOfWork inner, Rendezvous meeting) : IUnitOfWork
    {
        public async Task SaveChanges(CancellationToken cancellationToken = default)
        {
            await meeting.Meet();
            await inner.SaveChanges(cancellationToken);
        }

        public Task<T> InTransaction<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
            => inner.InTransaction(work, cancellationToken);
    }
}
