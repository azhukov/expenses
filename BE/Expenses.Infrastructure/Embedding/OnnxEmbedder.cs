using Expenses.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.ML.OnnxRuntime;

namespace Expenses.Infrastructure.Embedding;

/// <summary>
/// <c>multilingual-e5-small</c>, in process, on ONNX Runtime (D3 of add-semantic-expense-search).
/// Tokenise, run the network, average the hidden states over the real tokens, then normalise. One
/// session serves every caller, because <see cref="InferenceSession.Run(RunOptions, IReadOnlyDictionary{string, OrtValue}, IReadOnlyCollection{string})"/>
/// is thread-safe and a second copy of the model would only cost memory.
///
/// The e5 prefixes are applied here and nowhere else. The model was trained with them, and
/// leaving them off costs quality without any visible error, so callers only ever say which side a
/// text is on.
/// </summary>
internal sealed class OnnxEmbedder : IEmbedder, IDisposable
{
    public const string ModelFile = "model_qint8_avx512_vnni.onnx";

    public const string TokenizerFile = "sentencepiece.bpe.model";

    private readonly InferenceSession? _session;

    private readonly XlmRobertaTokenizer? _tokenizer;

    private readonly bool _takesTokenTypes;

    public OnnxEmbedder(EmbeddingOptions options, ILogger<OnnxEmbedder> logger)
    {
        // Revision and quantisation from MODEL.md, and the runtime release, which changes int8
        // results on its own (D3). Any of the three changing makes every stored vector stale (D5).
        Model = $"multilingual-e5-small@614241f6-int8-ort{OrtEnv.Instance().GetVersionString()}";

        var model = Path.Combine(options.ModelPath, ModelFile);
        var tokenizer = Path.Combine(options.ModelPath, TokenizerFile);
        if (string.IsNullOrWhiteSpace(options.ModelPath) || !File.Exists(model) || !File.Exists(tokenizer))
        {
            logger.LogWarning(
                "No embedding model at '{ModelPath}'. Search matches by spelling only and nothing is embedded.",
                options.ModelPath);
            return;
        }

        try
        {
            _tokenizer = XlmRobertaTokenizer.Load(tokenizer);
            _session = new InferenceSession(model);
            _takesTokenTypes = _session.InputMetadata.ContainsKey("token_type_ids");
        }
        catch (Exception exception) when (exception is OnnxRuntimeException or IOException or InvalidOperationException or ArgumentException)
        {
            // A file that is present but unreadable is the same state as a missing one, louder.
            logger.LogError(exception, "The embedding model at '{ModelPath}' could not be loaded.", options.ModelPath);
            _session?.Dispose();
            _session = null;
            _tokenizer = null;
        }
    }

    public string Model { get; }

    public bool IsAvailable => _session is not null;

    public Task<IReadOnlyList<float[]>> EmbedQueries(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<float[]>>(Embed("query: ", texts, cancellationToken));

    public Task<IReadOnlyList<float[]>> EmbedDocuments(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<float[]>>(Embed("passage: ", texts, cancellationToken));

    public void Dispose() => _session?.Dispose();

    private static void Normalise(float[] vector)
    {
        var norm = Math.Sqrt(vector.Sum(value => (double)value * value));
        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] = (float)(vector[i] / norm);
        }
    }

    private List<float[]> Embed(string prefix, IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        if (_session is null || _tokenizer is null)
        {
            throw new InvalidOperationException("The embedding model is not available.");
        }

        // One text per run, never a batch. The int8 model quantises activations with a scale taken
        // over the whole input tensor, so a text batched with others, or padded to their length,
        // comes out up to 1e-2 different from the same text alone. That would make a stored vector
        // depend on which other texts a sweep happened to embed with it, and stop it matching a query,
        // which is always embedded alone. Receipt lines are short, so a whole-ledger backfill one at a
        // time still takes seconds.
        var vectors = new List<float[]>(texts.Count);
        foreach (var text in texts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            vectors.Add(Run(_session, _tokenizer.Encode(prefix + text)));
        }

        return vectors;
    }

    private float[] Run(InferenceSession session, long[] ids)
    {
        long[] shape = [1, ids.Length];
        using var inputIds = OrtValue.CreateTensorValueFromMemory(ids, shape);
        using var attentionMask = OrtValue.CreateTensorValueFromMemory(Enumerable.Repeat(1L, ids.Length).ToArray(), shape);
        using var tokenTypes = _takesTokenTypes ? OrtValue.CreateTensorValueFromMemory(new long[ids.Length], shape) : null;

        var inputs = new Dictionary<string, OrtValue> { ["input_ids"] = inputIds, ["attention_mask"] = attentionMask };
        if (tokenTypes is not null)
        {
            inputs["token_type_ids"] = tokenTypes;
        }

        using var runOptions = new RunOptions();
        using var outputs = session.Run(runOptions, inputs, [session.OutputNames[0]]);
        var hidden = outputs[0].GetTensorDataAsSpan<float>();
        var dimensions = (int)outputs[0].GetTensorTypeAndShape().Shape[2];

        // The mean over every token, since none is padding, then unit length (MODEL.md).
        var pooled = new float[dimensions];
        for (var token = 0; token < ids.Length; token++)
        {
            for (var d = 0; d < dimensions; d++)
            {
                pooled[d] += hidden[(token * dimensions) + d];
            }
        }

        for (var d = 0; d < dimensions; d++)
        {
            pooled[d] /= ids.Length;
        }

        Normalise(pooled);

        return pooled;
    }
}
