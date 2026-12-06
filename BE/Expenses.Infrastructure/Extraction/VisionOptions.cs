namespace Expenses.Infrastructure.Extraction;

internal sealed class VisionOptions
{
    /// <summary>The Claude model asked to read the receipt image.</summary>
    public string ModelId { get; set; } = "claude-sonnet-5";

    /// <summary>
    /// Never committed: supplied via environment or user-secrets. Empty means the stage is not
    /// configured to run at all, which is an ordinary outcome (D32), not a startup failure.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Configured rather than compiled in so a test can point it somewhere that is not the real API (D26).</summary>
    public string BaseAddress { get; set; } = "https://api.anthropic.com";

    /// <summary>
    /// Bounded, because ingestion may never wait indefinitely on a model response. A long receipt
    /// measured over 20 s, so 30 s timed out in production; this stays under HttpClient's own 100 s. When it runs out
    /// the stage produced nothing, which is an outcome the cascade already handles everywhere.
    /// </summary>
    public int TimeoutMilliseconds { get; set; } = 90000;

    /// <summary>
    /// The ceiling on the answer, thinking included. A 14-line receipt measured about 2,300 tokens of
    /// JSON alone, and an answer cut short is no answer.
    /// </summary>
    public int MaxTokens { get; set; } = 16000;

    /// <summary>
    /// output_config.effort sent with each request ("low", "medium", "high"…); empty leaves the
    /// model's default. Low skips thinking on a transcription task: 16.6 s against 21.6 s measured.
    /// </summary>
    public string Effort { get; set; } = "low";
}
