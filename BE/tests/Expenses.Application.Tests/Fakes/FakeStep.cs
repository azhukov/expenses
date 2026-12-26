using Expenses.Application.Dtos;
using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;

namespace Expenses.Application.Tests.Fakes;

/// <summary>
/// A step that returns what the test told it to and counts its runs, so "the vision step does not
/// run behind a retrieved invoice" is an assertion rather than an inference (D28).
/// </summary>
internal sealed class FakeStep(
    string name,
    Func<ExtractionStepRequest, ExtractionStepResult?> behaviour) : IExtractionStep
{
    public string Name { get; } = name;

    /// <summary>False unless <see cref="ReadingImage"/> says otherwise, like the fiscal step.</summary>
    public bool ReadsImage { get; private set; }

    public int Runs { get; private set; }

    /// <summary>What the step was given when it last ran, so threading can be asserted (D29).</summary>
    public ExtractionStepRequest? LastRequest { get; private set; }

    public static FakeStep Producing(string name, ExtractionStepResult result)
        => new(name, _ => result);

    public static FakeStep Silent(string name) => new(name, _ => null);

    /// <summary>
    /// The deterministic step answering with a whole invoice and the identifier only the
    /// verification service knows, recorded as having come from there (D24).
    /// </summary>
    public static FakeStep Retrieving(string name, ExtractionStepResult result, FiscalIdentifiers identifiers)
        => new(name, _ => result.Carrying(identifiers, FiscalInvoice.FiscalSource.RetrievedFromService, null));

    /// <summary>A step that read the invoice code as printed text, which is never exact (D20).</summary>
    public static FakeStep ReadingText(string name, ExtractionStepResult result, FiscalIdentifiers identifiers)
        => new(name, _ => result.Carrying(identifiers, FiscalInvoice.FiscalSource.ReadAsText, null));

    /// <summary>
    /// A step that established fiscal identity but read no lines: the run continues past it,
    /// carrying what it found (D29).
    /// </summary>
    public static FakeStep FiscalOnly(string name, FiscalIdentifiers identifiers, string? payload = null)
        => new(name, _ => ExtractionStepResult.FiscalOnly(
            name,
            identifiers,
            FiscalInvoice.FiscalSource.DecodedFromCode,
            payload));

    /// <summary>
    /// A step that tried for the invoice, got nothing (no identity, no lines) and says why, as the
    /// fiscal step does on every path that is not a retrieval (D44).
    /// </summary>
    public static FakeStep Diagnosing(string name, FiscalDiagnosis diagnosis)
        => new(name, _ => ExtractionStepResult.FiscalOnly(
            name,
            FiscalIdentifiers.None,
            FiscalInvoice.FiscalSource.None,
            diagnosis: diagnosis));

    /// <summary>
    /// Marks the step as one that needs an image, like the vision step, so that a run with no image
    /// can be shown never to reach it (D37).
    /// </summary>
    public FakeStep ReadingImage()
    {
        ReadsImage = true;
        return this;
    }

    public Task<ExtractionStepResult?> Run(
        ExtractionStepRequest request,
        CancellationToken cancellationToken = default)
    {
        Runs++;
        LastRequest = request;

        return Task.FromResult(behaviour(request));
    }
}
