using Expenses.Application.Services;
using Expenses.Domain.Entities;
using static Expenses.Domain.Entities.FiscalInvoice;

namespace Expenses.Application.Tests.Extraction;

/// <summary>
/// purchase-recording, "An exact invoice code comes from the fiscal code or the tax service"
/// (add-families D5): which codes a purchase or a capture carries may block another.
/// </summary>
public sealed class InvoiceCodesTests
{
    private const string Ikof = "32AA324CFF5030271E16D59F7F8EF636";

    private const string Address = "https://mapr.tax.gov.me/ic/#/verify?iic=" + Ikof + "&tin=02365928";

    [Theory]
    [InlineData(Address, Ikof)]
    [InlineData("https://mapr.tax.gov.me/ic/#/verify?tin=02365928", null)]
    [InlineData("https://cards.example.com/member/0042", null)]
    [InlineData("LOYALTY-0042", null)]
    [InlineData(null, null)]
    public void Only_an_address_naming_the_code_states_it(string? payload, string? expected)
        => Assert.Equal(expected, FiscalIdentity.InvoiceCodeStatedBy(payload));

    [Theory]
    [InlineData(FiscalSource.SuppliedAtUpload)]
    [InlineData(FiscalSource.DecodedFromCode)]
    [InlineData(FiscalSource.RetrievedFromService)]
    [InlineData(FiscalSource.None)]
    public void A_code_the_payload_states_is_exact_however_the_capture_was_read(FiscalSource source)
        => Assert.Equal([Ikof], InvoiceCodes.Exact(InvoiceCodes.CarriedBy(Address, jikr: null, source)));

    [Fact]
    public void A_payload_states_its_code_even_where_other_values_were_read_as_text()
        => Assert.Equal([Ikof], InvoiceCodes.Exact(InvoiceCodes.CarriedBy(Address, jikr: null, FiscalSource.ReadAsText)));

    [Theory]
    [InlineData(FiscalSource.SuppliedAtUpload)]
    [InlineData(FiscalSource.DecodedFromCode)]
    public void Plain_text_is_no_code_at_all(FiscalSource source)
    {
        var fiscal = InvoiceCodes.CarriedBy("LOYALTY-0042", jikr: null, source);

        Assert.Empty(InvoiceCodes.Exact(fiscal));
        Assert.Empty(InvoiceCodes.Any(fiscal));
    }

    [Fact]
    public void A_code_read_as_text_is_known_and_not_exact()
    {
        var fiscal = FiscalInvoice.Create();
        fiscal.RecordExtractedIdentifiers(Ikof, jikr: null, FiscalSource.ReadAsText);

        Assert.Empty(InvoiceCodes.Exact(fiscal));
        Assert.Equal([Ikof], InvoiceCodes.Any(fiscal));
    }

    [Fact]
    public void A_code_recorded_without_its_payload_is_exact_unless_read_as_text()
    {
        var fiscal = FiscalInvoice.Create();
        fiscal.SupplyIdentifiers("SUPPLIED", jikr: null);
        fiscal.RecordExtractedIdentifiers("DECODED", jikr: null, FiscalSource.DecodedFromCode);

        Assert.Equal(["DECODED", "SUPPLIED"], InvoiceCodes.Exact(fiscal).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void No_invoice_has_no_codes()
    {
        Assert.Empty(InvoiceCodes.Exact(null));
        Assert.Empty(InvoiceCodes.Any(null));
    }
}
