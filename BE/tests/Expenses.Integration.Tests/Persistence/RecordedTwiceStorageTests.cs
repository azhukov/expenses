using Expenses.Application.Interfaces;
using Expenses.Application.Services;
using Expenses.Domain.Entities;
using Expenses.Infrastructure;
using Expenses.Infrastructure.Persistence;
using Expenses.Integration.Tests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Expenses.Integration.Tests.Persistence;

/// <summary>
/// purchase-recording, "Purchases recorded twice in a family are marked" (add-families D9): marking a
/// page costs one query however many purchases it holds.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RecordedTwiceStorageTests(PostgresFixture postgres)
{
    private static readonly DateTime s_at = new(2026, 8, 19, 14, 3, 0, DateTimeKind.Unspecified);

    [Fact]
    public async Task A_page_of_purchases_is_marked_with_one_extra_query()
    {
        var log = new CommandLog();
        await using var services = new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(log).SetMinimumLevel(LogLevel.Information))
            .AddExpensesInfrastructure(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [$"ConnectionStrings:{ExpensesInfrastructure.ConnectionName}"] = await postgres.ProvisionAnother("recorded_twice"),
                })
                .Build())
            .AddSingleton<ICurrentUser>(new FixedCurrentUser(TestUsers.First, familyId: 1))
            .BuildServiceProvider();
        await services.PrepareExpensesDatabase(applyMigrations: true);

        using (var scope = services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ExpensesDbContext>();

            await context.Database.ExecuteSqlRawAsync("""
                INSERT INTO families (name) VALUES ('Home');
                INSERT INTO users (email, is_admin) VALUES ('friend@example.com', false);
                UPDATE users SET family_id = 1;
                """);

            for (int i = 0; i < 5; i++)
            {
                var invoice = FiscalInvoice.Create();
                invoice.SupplyIdentifiers($"INVOICE-{i}", jikr: null);
                context.Purchases.Add(Purchase.Record(
                    TestUsers.First,
                    s_at.AddDays(i),
                    1.00m,
                    [Expense.Record("Coffee", 1.00m)],
                    fiscal: invoice,
                    extraction: Purchase.ExtractionState.Extracted));
            }

            await context.SaveChangesAsync();
        }

        int one = await Commands(services, log, take: 1);
        int five = await Commands(services, log, take: 5);

        Assert.Equal(one, five);
        Assert.Single(log.Commands, command => command.Contains("fiscal_ikof_extracted = ANY", StringComparison.Ordinal));
    }

    private static async Task<int> Commands(ServiceProvider services, CommandLog log, int take)
    {
        using var scope = services.CreateScope();
        log.Commands.Clear();
        Assert.Equal(take, (await scope.ServiceProvider.GetRequiredService<PurchaseService>().List(take: take)).Count);
        return log.Commands.Count;
    }

    /// <summary>Collects the SQL EF Core reports having run.</summary>
    private sealed class CommandLog : ILoggerProvider, ILogger
    {
        public List<string> Commands { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (eventId == RelationalEventId.CommandExecuted)
            {
                Commands.Add(formatter(state, exception));
            }
        }

        public void Dispose()
        {
        }
    }
}
