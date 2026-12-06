using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Integration.Tests.Harness;
using ImageMagick;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Real receipts, photographed on a phone at full resolution, taken end to end over HTTP: captured,
/// read by the vision stage, confirmed into a purchase, and read back. Neither receipt's QR code
/// decodes (one is too dense for its print, the other too blurred), so the vision stage is the only
/// reader, which is the path a production capture took when it kept coming back unread.
///
/// The vision engine is <see cref="ClaudeVisionStub"/>, answering with the response the real Claude
/// API gave for each photograph, recorded once with the request the adapter sends (D26, D34). So the
/// suite is deterministic and free, and what it proves is everything around the model: the 8 MB
/// upload is accepted and shrunk before it is sent, the answer is mapped to lines in cents, the lines
/// confirm into a purchase whose saving is the receipt's own, and the stored image is the original.
/// <see cref="The_real_engine_reads_the_photograph"/> runs the same photographs against the real API.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ReceiptPhotoCaptureTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string IdeaRozino = "idea-rozino";

    private const string CunguBudva = "cungu-budva";

    public static readonly TheoryData<string> Receipts = [IdeaRozino, CunguBudva];

    /// <summary>
    /// IDEA Budva Rozino, 2 Dec 2026: eight lines, two of them weighed to four places and four of
    /// them discounted by a printed percentage, under a total of 13,34.
    /// </summary>
    private static readonly PhotographedReceipt s_idea = new(
        Name: IdeaRozino,
        Merchant: "IDEA Budva Rozino",
        OccurredAt: new DateTime(2026, 12, 2, 12, 25, 43),
        Total: 13.34m,
        Lines:
        [
            new("BIJELI LUK U GRANULAMA 30 GR SAFKOM", 1.29m),
            new("BIBER CRNI MLJEVENI 50 GR SAFRAMKOM", 2.49m),
            new("PILECI BATAK KARABATAK MAP CCA 4KG", 2.50m),
            new("PILECI BATAK KARABATAK MAP CCA 4KG", 2.42m),
            new("MANDARINA DOMACA M", 1.19m),
            new("ZACIN PILETINA 30GR 4 VRSTE SIRAKOM", 1.05m),
            new("DODATAK JELU GRILL PILETINA 60 GKOM", 2.25m),
            new("BIO MM KESA", 0.15m),
        ],

        // Each printed percentage taken of its line's extended list price and brought to cents on its
        // own, as PrintedLineMoney does so the discount check compares two independently read
        // numbers: 0,26 + 0,60 + 0,63 (20,0401% of 3,1237) + 0,61 (of 3,0239). A cent more than the
        // exact 2,092, and two more than list minus paid line by line.
        Saving: 2.10m);

    /// <summary>CUNGU &amp; CO, Prodavnica Budva, 2 Dec 2026: one folding chair at 7,99, creased and blurred.</summary>
    private static readonly PhotographedReceipt s_cungu = new(
        Name: CunguBudva,
        Merchant: "CUNGU & CO d.o.o.",
        OccurredAt: new DateTime(2026, 12, 2, 12, 18, 15),
        Total: 7.99m,
        Lines: [new("FOR STOLICA SKLOPIVA 224737 10/P 37", 7.99m)],
        Saving: 0m);

    private ClaudeVisionStub _vision = null!;
    private FiscalPortalStub _portal = null!;
    private ExpensesApi _api = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync() => postgres.Migrate();

    public async Task DisposeAsync()
    {
        _client?.Dispose();

        if (_api is not null)
        {
            await _api.DisposeAsync();
        }

        if (_vision is not null)
        {
            await _vision.DisposeAsync();
        }

        if (_portal is not null)
        {
            await _portal.DisposeAsync();
        }
    }

    [Theory]
    [MemberData(nameof(Receipts))]
    public async Task A_photograph_is_read_by_vision(string name)
    {
        var receipt = Receipt(name);
        await Start(receipt);

        var captured = await Capture(receipt);

        // Read in full and arithmetically sound, but held for review: the engine reported less than
        // 0.70 confidence in values arithmetic cannot check (IDEA's "kom" units, CUNGU's blurred
        // description), and those are a person's to accept (D20).
        Assert.Equal("NeedsReview", captured.GetProperty("state").GetString());
        Assert.NotNull(captured.GetProperty("tempKey").GetString());

        var result = captured.GetProperty("result");
        Assert.Equal("claude-vision", result.GetProperty("engineName").GetString());
        Assert.Contains("vision", Strings(result.GetProperty("stepsRun")));
        Assert.Equal(receipt.Merchant, result.GetProperty("merchantName").GetString());
        Assert.Equal(receipt.OccurredAt, result.GetProperty("occurredAt").GetDateTime());
        Assert.Equal(receipt.Total, result.GetProperty("total").GetDecimal());

        var candidates = result.GetProperty("candidates").EnumerateArray().ToList();
        Assert.Equal(receipt.Lines.Select(line => line.Description), candidates.Select(c => c.GetProperty("description").GetString()));
        Assert.Equal(receipt.Lines.Select(line => line.Amount), candidates.Select(c => c.GetProperty("amount").GetDecimal()));

        // Read in cents, the lines add up to the receipt's own total and every check passes.
        Assert.Equal(receipt.Total, candidates.Sum(c => c.GetProperty("amount").GetDecimal()));
        // Every check passes, IDEA's weighed discounted lines included: each sits within the cent
        // that bringing a four-place till line to cents can move it.
        Assert.True(captured.GetProperty("validation").GetProperty("passed").GetBoolean());
    }

    /// <summary>
    /// The phone's 8 MB photograph is over the Messages API's 5 MB image limit, which it refuses with
    /// a 400: what reaches the engine is a JPEG no longer than the edge Claude reads.
    /// </summary>
    [Theory]
    [MemberData(nameof(Receipts))]
    public async Task The_engine_is_sent_the_photograph_shrunk(string name)
    {
        var receipt = Receipt(name);
        await Start(receipt);

        await Capture(receipt);

        var source = Assert.Single(_vision.Requests)
            .GetProperty("messages")[0].GetProperty("content")[0].GetProperty("source");
        Assert.Equal("image/jpeg", source.GetProperty("media_type").GetString());

        byte[] sent = Convert.FromBase64String(source.GetProperty("data").GetString()!);
        Assert.True(sent.Length < 5 * 1024 * 1024 / 4 * 3, $"{sent.Length} bytes were sent.");

        using var image = new MagickImage(sent);
        Assert.Equal(1568u, Math.Max(image.Width, image.Height));

        // Portrait, as photographed: the EXIF orientation was applied, not lost.
        Assert.True(image.Height > image.Width);
    }

    /// <summary>Neither QR code decodes, so the verification service is never asked.</summary>
    [Theory]
    [MemberData(nameof(Receipts))]
    public async Task An_undecodable_code_never_reaches_the_verification_service(string name)
    {
        var receipt = Receipt(name);
        await Start(receipt);

        var captured = await Capture(receipt);

        Assert.Empty(_portal.Requests);
        Assert.Equal("None", captured.GetProperty("fiscalSource").GetString());
    }

    [Theory]
    [MemberData(nameof(Receipts))]
    public async Task A_read_photograph_confirms_into_a_purchase(string name)
    {
        var receipt = Receipt(name);
        await Start(receipt);

        var captured = await Capture(receipt);
        var result = captured.GetProperty("result");

        // What the review screen submits when the user accepts the reading unchanged.
        var response = await _client.PostAsJsonAsync(
            "/purchases",
            new
            {
                occurredAt = result.GetProperty("occurredAt").GetDateTime(),
                amount = result.GetProperty("total").GetDecimal(),
                merchant = new { text = result.GetProperty("merchantName").GetString() },
                expenses = result.GetProperty("candidates").EnumerateArray().Select(candidate => new
                {
                    description = candidate.GetProperty("description").GetString(),
                    amount = candidate.GetProperty("amount").GetDecimal(),
                    quantity = Decimal(candidate, "quantity"),
                    unitRaw = String(candidate, "unitRaw"),
                    unitPrice = Decimal(candidate, "unitPrice"),
                    listUnitPrice = Decimal(candidate, "listUnitPrice"),
                    discountAmount = Decimal(candidate, "discountAmount"),
                }),
                capture = new
                {
                    tempKey = captured.GetProperty("tempKey").GetString(),
                    state = captured.GetProperty("state").GetString(),
                },
            },
            ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        long id = (await ExpensesApi.Read<JsonElement>(response)).GetProperty("id").GetInt64();

        var purchase = await ExpensesApi.Read<JsonElement>(await _client.GetAsync($"/purchases/{id}"));
        Assert.Equal(receipt.Total, purchase.GetProperty("amount").GetDecimal());
        Assert.Equal(receipt.OccurredAt, purchase.GetProperty("occurredAt").GetDateTime());
        Assert.Equal(receipt.Merchant, purchase.GetProperty("merchantRaw").GetString());
        Assert.Equal(receipt.Lines.Length, purchase.GetProperty("expenses").GetArrayLength());
        Assert.Equal(receipt.Saving, purchase.GetProperty("totalSaving").GetDecimal());
        Assert.Equal("NeedsReview", purchase.GetProperty("extractionState").GetString());
        Assert.True(purchase.GetProperty("hasReceiptImage").GetBoolean());

        // The photograph kept is the one uploaded, byte for byte: only the engine's copy was shrunk.
        var download = await _client.GetAsync($"/purchases/{id}/receipt/content");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(receipt.Photograph, await download.Content.ReadAsByteArrayAsync());
    }

    /// <summary>
    /// The same photographs, read by the real Claude API rather than its recording. Manual only: it
    /// costs money and a model's reading is not fixed, so it asserts what any good reading has.
    /// Set <c>Extraction__Vision__ApiKey</c>, remove the <c>Skip</c>, run it by name, and put the
    /// <c>Skip</c> back before committing.
    /// </summary>
    [Theory(Skip = "Manual only: calls the real Claude API and costs money. Set Extraction__Vision__ApiKey " +
        "and remove this Skip to run it against api.anthropic.com.")]
    [MemberData(nameof(Receipts))]
    public async Task The_real_engine_reads_the_photograph(string name)
    {
        string apiKey = Environment.GetEnvironmentVariable("Extraction__Vision__ApiKey")
            ?? Environment.GetEnvironmentVariable("Extraction__Vision__ApiKey", EnvironmentVariableTarget.User)
            ?? throw new InvalidOperationException("Set Extraction__Vision__ApiKey before running this test.");

        var receipt = Receipt(name);
        _portal = await FiscalPortalStub.WithNoRecord();
        _api = new ExpensesApi(
            postgres.ConnectionString,
            ("Extraction:Portal:BaseAddress", _portal.BaseAddress),
            ("Extraction:Vision:ApiKey", apiKey));
        _client = _api.CreateClient();
        _client.Timeout = TimeSpan.FromMinutes(3);

        var captured = await Capture(receipt);
        var result = captured.GetProperty("result");

        // Which of the two depends on the confidence the model reports this time, which varies from
        // run to run; that the numbers were read right does not.
        Assert.Contains(captured.GetProperty("state").GetString(), new[] { "Extracted", "NeedsReview" });
        Assert.True(captured.GetProperty("validation").GetProperty("passed").GetBoolean());
        Assert.Equal("claude-vision", result.GetProperty("engineName").GetString());
        Assert.Equal(receipt.Total, result.GetProperty("total").GetDecimal());
        Assert.Equal(receipt.OccurredAt, result.GetProperty("occurredAt").GetDateTime());
        Assert.Equal(receipt.Lines.Length, result.GetProperty("candidates").GetArrayLength());
        Assert.Equal(receipt.Total, result.GetProperty("candidates").EnumerateArray().Sum(c => c.GetProperty("amount").GetDecimal()));
    }

    private static PhotographedReceipt Receipt(string name) => name == IdeaRozino ? s_idea : s_cungu;

    private async Task Start(PhotographedReceipt receipt)
    {
        _vision = await ClaudeVisionStub.Answering($"claude-vision-response-{receipt.Name}.json");

        // A service with no record of anything, so a decoded code could never be fetched: the
        // assertion that it is not asked at all is then about decoding, not about the answer.
        _portal = await FiscalPortalStub.WithNoRecord();

        _api = new ExpensesApi(
            postgres.ConnectionString,
            ("Extraction:Portal:BaseAddress", _portal.BaseAddress),
            ("Extraction:Vision:BaseAddress", _vision.BaseAddress),
            ("Extraction:Vision:ApiKey", "test-key"));
        _client = _api.CreateClient();
    }

    private async Task<JsonElement> Capture(PhotographedReceipt receipt)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(receipt.Photograph);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "file", $"{receipt.Name}.jpg");

        var response = await _client.PostAsync("/receipts/capture", form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await ExpensesApi.Read<JsonElement>(response);
    }

    private static IEnumerable<string?> Strings(JsonElement array) => array.EnumerateArray().Select(item => item.GetString());

    private static decimal? Decimal(JsonElement element, string property)
        => element.GetProperty(property) is { ValueKind: JsonValueKind.Number } value ? value.GetDecimal() : null;

    private static string? String(JsonElement element, string property)
        => element.GetProperty(property) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private sealed record PhotographedReceipt(
        string Name,
        string Merchant,
        DateTime OccurredAt,
        decimal Total,
        PrintedLine[] Lines,
        decimal Saving)
    {
        public byte[] Photograph => File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", $"receipt-{Name}.jpg"));
    }

    private sealed record PrintedLine(string Description, decimal Amount);
}
