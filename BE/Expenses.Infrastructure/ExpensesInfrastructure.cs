using Expenses.Application.Dtos;
using Expenses.Application.Interfaces;
using Expenses.Application.Services;
using Expenses.Infrastructure.Embedding;
using Expenses.Infrastructure.Extraction;
using Expenses.Infrastructure.Persistence;
using Expenses.Infrastructure.Persistence.Configurations;
using Expenses.Infrastructure.Receipts;
using Expenses.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Expenses.Infrastructure;

/// <summary>
/// The single entry point both hosts call (D1). `Expenses.Api` and `Expenses.Mcp` reference this
/// project for exactly this method and touch nothing else in it, which is what keeps configuration
/// and wiring from existing twice.
/// </summary>
public static class ExpensesInfrastructure
{
    public const string ConnectionName = "Expenses";

    public static IServiceCollection AddExpensesInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        string connection = configuration.GetConnectionString(ConnectionName)
            ?? throw new InvalidOperationException(
                $"No connection string named '{ConnectionName}' is configured.");

        services.AddDbContext<ExpensesDbContext>(options => options
            .UseNpgsql(connection)

            // Categories are seeded and user-editable, so they are upserted by code rather than
            // declared as model-managed rows: a rename and a user's own categories both survive a
            // re-run (D15). Units go the other way, by HasData, because nobody edits them. Unit
            // aliases are neither: the migration that creates them inserts the starting set once,
            // so one the user removed is not restored here.
            .UseAsyncSeeding((context, _, cancellationToken) =>
                CategorySeed.Apply((ExpensesDbContext)context, cancellationToken))
            .UseSeeding((context, _) =>
                CategorySeed.Apply((ExpensesDbContext)context).GetAwaiter().GetResult()));

        services.AddScoped<IPurchaseRepository, PurchaseRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IUnitRepository, UnitRepository>();
        services.AddScoped<IUnitAliasRepository, UnitAliasRepository>();
        services.AddScoped<IMerchantRepository, MerchantRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IFamilyRepository, FamilyRepository>();
        services.AddScoped<IUnitOfWork, ExpensesUnitOfWork>();

        // Registered here rather than in the host: which dependency has to answer before this
        // process can serve is a fact about the wiring, and the wiring lives in one place (D1). A
        // host that publishes no probe endpoint is merely not asking.
        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>(
                DatabaseHealthCheck.Name,
                tags: [HealthTags.Ready])
            .AddCheck<EmbeddingHealthCheck>(
                EmbeddingHealthCheck.Name,
                tags: [HealthTags.Ready]);

        // The receipt store is a directory, not a table: the bytes are files and the ledger holds
        // the reference (D11).
        var receipts = Bind<ReceiptStoreOptions>(configuration, "Receipts");
        services.AddSingleton(receipts);
        services.AddSingleton<IReceiptImageStore, ReceiptFileStore>();

        // A distinct root from the permanent store's, so a capture waiting to be confirmed is never
        // mistaken for a confirmed receipt by a naive directory walk over either one.
        var temporaryReceipts = Bind<TemporaryReceiptStoreOptions>(configuration, "TemporaryReceipts");
        services.AddSingleton(temporaryReceipts);
        services.AddSingleton<ITemporaryReceiptStore, TemporaryReceiptFileStore>();

        // A singleton because candidates are transient and shared across scopes: the background
        // drain produces them and a later request reads them, both within one process (D12).
        services.AddSingleton<IExtractionCandidateStore, InMemoryExtractionCandidateStore>();

        AddExtraction(services, configuration);

        // In process, from files the image ships (D3, D4 of add-semantic-expense-search). A singleton:
        // the model is loaded once and its session is safe to share. Without the files it reports
        // itself unavailable, and search matches by spelling alone.
        services.AddSingleton(Bind<EmbeddingOptions>(configuration, "Embedding"));
        services.AddSingleton<IEmbedder, OnnxEmbedder>();
        services.AddScoped<ISearchIndex, PostgresSearchIndex>();
        services.AddScoped<ILedgerSearch, PostgresLedgerSearch>();

        // Registered in every host but enabled by configuration in the API's alone, so this stays the
        // one entry point both hosts call (D1) and still only one of them writes vectors (D5).
        services.AddSingleton(Bind<EmbeddingSweepOptions>(configuration, "Embedding:Sweep"));
        services.AddHostedService<EmbeddingSweep>();

        AddUseCases(services);

        return services;
    }

    /// <summary>
    /// The two extraction steps, in run order: the deterministic one, then vision (D28). The vision
    /// step is a placeholder here and a real engine later; nothing about the shape changes when it
    /// becomes real, which is why it is built now.
    /// </summary>
    private static void AddExtraction(IServiceCollection services, IConfiguration configuration)
    {
        var extraction = Bind<ExtractionOptions>(configuration, "Extraction");
        var placeholder = Bind<PlaceholderOptions>(configuration, "Extraction:Placeholder");

        services.AddSingleton(extraction);
        services.AddSingleton(placeholder);

        // No options of its own: the preprocessing ladder the budget bounded is gone, because the
        // measured hit needed none of it and no amount of it rescued a measured miss (D21).
        services.AddSingleton<IFiscalCodeDecoder>(new FiscalCodeDecoder());

        // A singleton, so that an invoice already retrieved stays retrieved: the answer is cached on
        // the client, and a request that leaves the building is worth more care than a local one.
        services.AddSingleton(Bind<PortalOptions>(configuration, "Extraction:Portal"));
        services.AddHttpClient(FiscalPortalClient.ClientName);
        services.AddSingleton<IFiscalInvoiceRetrieval>(provider => new FiscalPortalClient(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<PortalOptions>(),
            provider.GetRequiredService<ILogger<FiscalPortalClient>>()));

        // The real vision engine (D28). Registered behind the port so it can be resolved and
        // exercised on its own, the same way FiscalPortalClient is above.
        services.AddSingleton(Bind<VisionOptions>(configuration, "Extraction:Vision"));
        services.AddHttpClient(ClaudeVisionReceiptExtractor.ClientName);

        // "Extraction:Vision:Engine" is a test-only lever, undocumented in appsettings.json, exactly
        // like "Extraction:Placeholder:Outcome": a suite that needs a free, deterministic engine asks
        // for the placeholder by name rather than the real adapter being made internals-visible to it
        // (D33).
        bool usePlaceholder = string.Equals(
            configuration["Extraction:Vision:Engine"],
            "placeholder",
            StringComparison.OrdinalIgnoreCase);

        services.AddSingleton<IReceiptExtractor>(provider => usePlaceholder
            ? new PlaceholderReceiptExtractor(
                provider.GetRequiredService<PlaceholderOptions>(),
                VisionStep.StepName)
            : new ClaudeVisionReceiptExtractor(
                provider.GetRequiredService<IHttpClientFactory>(),
                provider.GetRequiredService<VisionOptions>(),
                VisionStep.StepName,
                provider.GetRequiredService<ILogger<ClaudeVisionReceiptExtractor>>()));

        // Registration order is run order, and there is nothing else to it (D28). The deterministic
        // step first: where it answers, the tax authority has stated the invoice and nothing behind
        // it is asked for a second opinion (D22).
        services.AddSingleton<IExtractionStep>(provider => new FiscalStep(
            provider.GetRequiredService<IFiscalCodeDecoder>(),
            provider.GetRequiredService<IFiscalInvoiceRetrieval>(),
            provider.GetRequiredService<ILogger<FiscalStep>>()));

        // One vision tier, not two. Both were configured instances of the same placeholder, so the
        // escalation between them never chose between two real engines, and at personal-ledger
        // volume the ladder saved single-digit dollars a year.
        services.AddSingleton<IExtractionStep>(provider => new VisionStep(
            provider.GetRequiredService<IReceiptExtractor>()));

        services.AddSingleton(provider => new ExtractionCascade(
            provider.GetServices<IExtractionStep>()));

        // The one piece of background processing this change keeps, unrelated to extraction:
        // extraction itself always runs synchronously in the request from here on.
        services.AddSingleton(Bind<OrphanCaptureSweepOptions>(configuration, "TemporaryReceipts:Sweep"));
        services.AddHostedService<OrphanCaptureSweep>();
    }

    /// <summary>
    /// The application services both adapters call. They are registered here because the
    /// composition root is here: an adapter reaches this project for one method and nothing else
    /// (D1).
    /// </summary>
    private static void AddUseCases(IServiceCollection services)
    {
        services.AddScoped<LedgerReaches>();
        services.AddScoped<MerchantService>();
        services.AddScoped<PurchaseService>();
        services.AddScoped<CategoryService>();
        services.AddScoped<UnitService>();
        services.AddScoped<ReceiptService>();
        services.AddScoped<ExpenseSearchService>();
        services.AddScoped<UserService>();
        services.AddScoped<FamilyService>();
        services.AddScoped<McpKeyAuthentication>();
    }

    private static TOptions Bind<TOptions>(IConfiguration configuration, string section)
        where TOptions : class, new()
    {
        var options = new TOptions();
        configuration.GetSection(section).Bind(options);

        return options;
    }
}
