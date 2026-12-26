using Expenses.Application.Dtos;
using Expenses.Application.Errors;
using Expenses.Application.Services;
using Expenses.Application.Tests.Fakes;
using Expenses.Domain.Entities;
using Expenses.Domain.Extraction;

namespace Expenses.Application.Tests.Purchases;

/// <summary>
/// Scenarios from purchase-recording, "Expense line detail": "Printed unit text alone satisfies the
/// rule", "A supplied unit code overrides the printed text", "An expense without a unit is
/// rejected"; and "Saving an expense line teaches a unit alias": "An unknown spelling is learned",
/// "Learning applies to direct recording", "A known alias is not overridden", "A matched unit
/// teaches nothing", "A code teaches nothing", "The earlier line decides within one save", "A
/// rejected save teaches nothing", "History is not re-matched", "An inferred unit confirmed
/// untouched teaches nothing", "An inferred unit confirmed unedited from candidates teaches
/// nothing", "A unit chosen in place of an inferred one is learned", "Marking a unit as inferred
/// does not supply one"; and from add-purchase-review-and-edit, "A revision teaches only pairings the
/// purchase did not carry": "An unchanged pairing teaches nothing", "A changed unit is learned". From receipt-ingestion: "A receipt whose units all match can be confirmed
/// unchanged", "A receipt with inferred units can be confirmed unchanged".
/// </summary>
public sealed class UnitLearningTests
{
    private static readonly DateTime s_occurred = new(2026, 8, 29, 14, 59, 22, DateTimeKind.Unspecified);

    private readonly InMemoryLedger _ledger = new();
    private readonly Unit _piece;
    private readonly Unit _pack;
    private readonly Unit _kilogram;

    public UnitLearningTests()
    {
        _piece = _ledger.Given(Unit.Create("PCS", "Piece", "pcs", Unit.UnitKind.Count));
        _pack = _ledger.Given(Unit.Create("PACK", "Pack", "pack", Unit.UnitKind.Count));
        _kilogram = _ledger.Given(Unit.Create("KG", "Kilogram", "kg", Unit.UnitKind.Mass));
        _ledger.Given(UnitAlias.Create(_piece.Id, "kom"));
    }

    private PurchaseService Purchases
        => new(_ledger, _ledger, _ledger, _ledger, new MerchantService(_ledger, _ledger), _ledger, _ledger, _ledger, _ledger, _ledger, _ledger.Reaches);

    private ReceiptService Receipts
        => new(_ledger, _ledger, _ledger, _ledger, _ledger, _ledger, _ledger, new ExtractionCascade([]), _ledger, _ledger, _ledger.Reaches);

    // ---- Resolving a line's unit from its printed text ---------------------

    [Fact]
    public async Task Printed_unit_text_alone_satisfies_the_rule()
    {
        var result = await Purchases.Record(s_occurred, 2.50m, [new ExpenseCommand("JAJA", 2.50m, UnitRaw: "KOM")]);

        var expense = Assert.Single(result.Purchase.Expenses);
        Assert.Equal(_piece.Id, expense.UnitId);
        Assert.Equal("KOM", expense.UnitRaw);
    }

    [Fact]
    public async Task A_supplied_unit_code_overrides_the_printed_text()
    {
        var result = await Purchases.Record(
            s_occurred,
            2.50m,
            [new ExpenseCommand("JAJA", 2.50m, UnitCode: "PACK", UnitRaw: "kom")]);

        Assert.Equal(_pack.Id, Assert.Single(result.Purchase.Expenses).UnitId);
    }

    [Fact]
    public async Task An_expense_whose_printed_unit_matches_nothing_is_rejected()
    {
        var error = await Assert.ThrowsAsync<ExpensesException>(() => Purchases.Record(
            s_occurred,
            0.10m,
            [new ExpenseCommand("Deposit", 0.10m, UnitRaw: "Pfand")]));

        Assert.Equal(ApplicationErrors.ExpenseUnitRequired, error.Error.Code);
        Assert.Empty(_ledger.Purchases);
        Assert.DoesNotContain(_ledger.UnitAliases, alias => alias.Alias == "pfand");
    }

    // ---- Learning ------------------------------------------------------------

    [Fact]
    public async Task An_unknown_spelling_is_learned()
    {
        var tempKey = _ledger.GivenTemporaryCapture([0xFF, 0xD8, 0xFF, 0x01]);

        var result = await Purchases.Record(
            s_occurred,
            2.50m,
            [new ExpenseCommand("JAJA", 2.50m, UnitCode: "PCS", UnitRaw: "KD")],
            capture: new CapturedReceiptCommand(tempKey, Purchase.ExtractionState.Extracted));

        var expense = Assert.Single(result.Purchase.Expenses);
        Assert.Equal(_piece.Id, expense.UnitId);
        Assert.Equal("KD", expense.UnitRaw);
        Assert.Equal(_piece.Id, AliasOf("kd"));
    }

    [Fact]
    public async Task Learning_applies_to_direct_recording()
    {
        await Purchases.Record(s_occurred, 3.00m, [new ExpenseCommand("Crackers", 3.00m, UnitCode: "PACK", UnitRaw: "kut")]);

        Assert.Equal(_pack.Id, AliasOf("kut"));
    }

    [Fact]
    public async Task Learning_applies_to_confirming_candidates()
    {
        var purchase = GivenExtractedPurchase(ExtractionCandidate.Propose(1, "JAJA", 2.50m, unitRaw: "KD"));

        await Receipts.ConfirmCandidates(purchase.Id, [new ExpenseCommand("JAJA", 2.50m, UnitCode: "PCS", UnitRaw: "KD")]);

        Assert.Equal(_piece.Id, AliasOf("kd"));
    }

    [Fact]
    public async Task A_known_alias_is_not_overridden()
    {
        var result = await Purchases.Record(
            s_occurred,
            2.50m,
            [new ExpenseCommand("JAJA", 2.50m, UnitCode: "PACK", UnitRaw: "KOM")]);

        Assert.Equal(_pack.Id, Assert.Single(result.Purchase.Expenses).UnitId);
        Assert.Equal(_piece.Id, AliasOf("kom"));
        Assert.Single(_ledger.UnitAliases);
    }

    [Fact]
    public async Task A_matched_unit_teaches_nothing()
    {
        var purchase = GivenExtractedPurchase(ExtractionCandidate.Propose(1, "JAJA", 2.50m, unitRaw: "KOM", unitId: _piece.Id));

        await Receipts.ConfirmCandidates(purchase.Id);

        Assert.Equal(["kom"], _ledger.UnitAliases.Select(alias => alias.Alias));
    }

    [Fact]
    public async Task A_code_teaches_nothing()
    {
        await Purchases.Record(s_occurred, 2.50m, [new ExpenseCommand("JAJA", 2.50m, UnitCode: "PCS", UnitRaw: "kg.")]);

        Assert.DoesNotContain(_ledger.UnitAliases, alias => alias.Alias == "kg");
    }

    [Fact]
    public async Task The_earlier_line_decides_within_one_save()
    {
        var result = await Purchases.Record(
            s_occurred,
            2.00m,
            [
                new ExpenseCommand("First", 1.00m, UnitCode: "PCS", UnitRaw: "zz"),
                new ExpenseCommand("Second", 1.00m, UnitCode: "PACK", UnitRaw: "zz"),
            ]);

        Assert.Equal(_piece.Id, AliasOf("zz"));
        Assert.Equal(_pack.Id, result.Purchase.Expenses[1].UnitId);
    }

    [Fact]
    public async Task A_rejected_save_teaches_nothing()
    {
        await Assert.ThrowsAsync<ExpensesException>(() => Purchases.Record(
            s_occurred,
            9.99m,
            [new ExpenseCommand("JAJA", 2.50m, UnitCode: "PCS", UnitRaw: "KD")]));

        Assert.Null(AliasOf("kd"));
    }

    [Fact]
    public async Task History_is_not_re_matched()
    {
        var earlier = _ledger.Given(Purchase.Record(
            userId: 1,
            s_occurred.AddDays(-1),
            2.50m,
            [Expense.Record("JAJA", 2.50m, unitRaw: "KD")]));

        await Purchases.Record(s_occurred, 2.50m, [new ExpenseCommand("JAJA", 2.50m, UnitCode: "PCS", UnitRaw: "KD")]);

        Assert.Equal(_piece.Id, AliasOf("kd"));
        Assert.Null(Assert.Single(earlier.Expenses).UnitId);
    }

    [Fact]
    public async Task A_receipt_whose_units_all_match_can_be_confirmed_unchanged()
    {
        var purchase = _ledger.Given(Purchase.Record(
            userId: 1,
            s_occurred,
            2.50m,
            [Expense.Record("Groceries", 2.50m)],
            receipt: _ledger.GivenReceiptFile([0xFF, 0xD8, 0xFF, 0x02]).AsReceipt(),
            extraction: Purchase.ExtractionState.NeedsReview));
        var vision = FakeStep.Producing(
            "vision",
            ExtractionStepResult.From(
                purchase.Id,
                "vision",
                "1.0",
                [
                    ExtractionCandidate.Propose(1, "JAJA", 1.00m, unitRaw: "KOM"),
                    ExtractionCandidate.Propose(2, "PARADAJZ", 1.50m, unitRaw: "KG"),
                ],
                total: 2.50m)).ReadingImage();

        await new ReceiptService(_ledger, _ledger, _ledger, _ledger, _ledger, _ledger, _ledger, new ExtractionCascade([vision]), _ledger, _ledger, _ledger.Reaches)
            .RerunExtraction(purchase.Id);
        var confirmed = await Receipts.ConfirmCandidates(purchase.Id);

        Assert.Equal(["PCS", "KG"], confirmed.Expenses.Select(expense => CodeOf(expense.UnitId)));
    }

    // ---- Inferred units -------------------------------------------------------

    [Fact]
    public async Task An_inferred_unit_confirmed_untouched_teaches_nothing()
    {
        var tempKey = _ledger.GivenTemporaryCapture([0xFF, 0xD8, 0xFF, 0x04]);

        var result = await Purchases.Record(
            s_occurred,
            0.20m,
            [new ExpenseCommand("Deposit", 0.20m, Quantity: 2m, UnitCode: "PCS", UnitRaw: "Pfand") { UnitInferred = true }],
            capture: new CapturedReceiptCommand(tempKey, Purchase.ExtractionState.Extracted));

        var expense = Assert.Single(result.Purchase.Expenses);
        Assert.Equal(_piece.Id, expense.UnitId);
        Assert.Equal("Pfand", expense.UnitRaw);
        Assert.Null(AliasOf("pfand"));
    }

    [Fact]
    public async Task An_inferred_unit_confirmed_unedited_from_candidates_teaches_nothing()
    {
        var candidate = ExtractionCandidate.Propose(1, "Milk", 1.50m, quantity: 1.5m, unitRaw: "LIT");
        candidate.InferUnit(_kilogram.Id);
        var purchase = GivenExtractedPurchase(candidate);

        var confirmed = await Receipts.ConfirmCandidates(purchase.Id);

        Assert.Equal(_kilogram.Id, Assert.Single(confirmed.Expenses).UnitId);
        Assert.Null(AliasOf("lit"));
    }

    [Fact]
    public async Task A_unit_chosen_in_place_of_an_inferred_one_is_learned()
    {
        var litre = _ledger.Given(Unit.Create("L", "Litre", "l", Unit.UnitKind.Volume));
        var tempKey = _ledger.GivenTemporaryCapture([0xFF, 0xD8, 0xFF, 0x05]);

        var result = await Purchases.Record(
            s_occurred,
            1.50m,
            [new ExpenseCommand("Milk", 1.50m, Quantity: 1.5m, UnitCode: "L", UnitRaw: "LIT")],
            capture: new CapturedReceiptCommand(tempKey, Purchase.ExtractionState.Extracted));

        Assert.Equal(litre.Id, Assert.Single(result.Purchase.Expenses).UnitId);
        Assert.Equal(litre.Id, AliasOf("lit"));
    }

    [Fact]
    public async Task Marking_a_unit_as_inferred_does_not_supply_one()
    {
        var error = await Assert.ThrowsAsync<ExpensesException>(() => Purchases.Record(
            s_occurred,
            0.10m,
            [new ExpenseCommand("Deposit", 0.10m, UnitRaw: "Pfand") { UnitInferred = true }]));

        Assert.Equal(ApplicationErrors.ExpenseUnitRequired, error.Error.Code);
    }

    [Fact]
    public async Task A_receipt_with_inferred_units_can_be_confirmed_unchanged()
    {
        var purchase = _ledger.Given(Purchase.Record(
            userId: 1,
            s_occurred,
            3.50m,
            [Expense.Record("Groceries", 3.50m)],
            receipt: _ledger.GivenReceiptFile([0xFF, 0xD8, 0xFF, 0x06]).AsReceipt(),
            extraction: Purchase.ExtractionState.NeedsReview));
        var vision = FakeStep.Producing(
            "vision",
            ExtractionStepResult.From(
                purchase.Id,
                "vision",
                "1.0",
                [
                    ExtractionCandidate.Propose(1, "JAJA", 1.00m, unitRaw: "KOM"),
                    ExtractionCandidate.Propose(2, "Deposit", 1.00m, quantity: 2m, unitRaw: "Pfand"),
                    ExtractionCandidate.Propose(3, "Cheese", 1.50m, quantity: 0.482m),
                ],
                total: 3.50m)).ReadingImage();

        await new ReceiptService(_ledger, _ledger, _ledger, _ledger, _ledger, _ledger, _ledger, new ExtractionCascade([vision]), _ledger, _ledger, _ledger.Reaches)
            .RerunExtraction(purchase.Id);
        var confirmed = await Receipts.ConfirmCandidates(purchase.Id);

        Assert.Equal(["PCS", "PCS", "KG"], confirmed.Expenses.Select(expense => CodeOf(expense.UnitId)));
        Assert.Equal(["kom"], _ledger.UnitAliases.Select(alias => alias.Alias));
    }

    // ---- Learning in a revision ----------------------------------------------

    [Fact]
    public async Task An_unchanged_pairing_teaches_nothing()
    {
        var purchase = GivenPurchaseWithLine("Pfand", _piece);

        await Purchases.Update(
            purchase.Id,
            s_occurred,
            0.50m,
            [new ExpenseCommand("PFAND", 0.50m, Quantity: 1m, UnitCode: "PCS", UnitRaw: "Pfand")]);

        Assert.Null(AliasOf("pfand"));
    }

    [Fact]
    public async Task A_changed_unit_is_learned()
    {
        var litre = _ledger.Given(Unit.Create("L", "Litre", "l", Unit.UnitKind.Volume));
        var purchase = GivenPurchaseWithLine("LIT", _kilogram);

        await Purchases.Update(
            purchase.Id,
            s_occurred,
            0.50m,
            [new ExpenseCommand("PFAND", 0.50m, Quantity: 1m, UnitCode: "L", UnitRaw: "LIT")]);

        Assert.Equal(litre.Id, AliasOf("lit"));
    }

    [Fact]
    public async Task A_line_added_in_a_revision_teaches_as_recording_does()
    {
        var purchase = GivenPurchaseWithLine("Pfand", _piece);

        await Purchases.Update(
            purchase.Id,
            s_occurred,
            1.50m,
            [
                new ExpenseCommand("PFAND", 0.50m, Quantity: 1m, UnitCode: "PCS", UnitRaw: "Pfand"),
                new ExpenseCommand("KESA", 1.00m, Quantity: 1m, UnitCode: "PACK", UnitRaw: "kut"),
            ]);

        Assert.Equal(_pack.Id, AliasOf("kut"));
        Assert.Null(AliasOf("pfand"));
    }

    [Fact]
    public async Task A_rejected_revision_teaches_nothing()
    {
        var purchase = GivenPurchaseWithLine("Pfand", _piece);

        await Assert.ThrowsAsync<ExpensesException>(() => Purchases.Update(
            purchase.Id,
            s_occurred,
            9.99m,
            [new ExpenseCommand("KESA", 1.00m, Quantity: 1m, UnitCode: "PACK", UnitRaw: "kut")]));

        Assert.Null(AliasOf("kut"));
    }

    private Purchase GivenPurchaseWithLine(string unitRaw, Unit unit)
        => _ledger.Given(Purchase.Record(
            userId: 1,
            s_occurred,
            0.50m,
            [Expense.Record("PFAND", 0.50m, quantity: 1m, unitId: unit.Id, unitRaw: unitRaw)]));

    private Purchase GivenExtractedPurchase(ExtractionCandidate candidate)
    {
        var purchase = _ledger.Given(Purchase.Record(
            userId: 1,
            s_occurred,
            candidate.Amount!.Value,
            [Expense.Record("Groceries", candidate.Amount!.Value)],
            receipt: _ledger.GivenReceiptFile([0xFF, 0xD8, 0xFF, 0x03]).AsReceipt(),
            extraction: Purchase.ExtractionState.Extracted));

        _ledger.Given(purchase.Id, ExtractionStepResult.From(purchase.Id, "vision", "1.0", [candidate], total: candidate.Amount));

        return purchase;
    }

    private long? AliasOf(string alias) => _ledger.UnitAliases.SingleOrDefault(existing => existing.Alias == alias)?.UnitId;

    private string? CodeOf(long? unitId)
        => new[] { _piece, _pack, _kilogram }.FirstOrDefault(unit => unit.Id == unitId)?.Code;
}
