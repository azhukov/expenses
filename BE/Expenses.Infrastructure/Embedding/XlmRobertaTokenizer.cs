using Microsoft.ML.Tokenizers;

namespace Expenses.Infrastructure.Embedding;

/// <summary>
/// SentencePiece in the vocabulary XLM-R was trained with. The SentencePiece model numbers its pieces
/// one way and the network expects fairseq's numbering, which reserves <c>&lt;pad&gt;</c> and shifts
/// every real piece up by one. Leave the shift out and every id is off by one, and the model still
/// returns a plausible vector for every input, just the wrong one. MODEL.md has the table, and the
/// reference fixture test is what proves it.
/// </summary>
internal sealed class XlmRobertaTokenizer(SentencePieceTokenizer pieces)
{
    private const int MaxTokens = 512;

    private const long Bos = 0;

    private const long Eos = 2;

    private const long Unknown = 3;

    private const int FairseqOffset = 1;

    public static XlmRobertaTokenizer Load(string modelFile)
    {
        using var stream = File.OpenRead(modelFile);

        return new XlmRobertaTokenizer(SentencePieceTokenizer.Create(stream, false, false));
    }

    /// <summary>The ids for one text, wrapped in <c>&lt;s&gt; … &lt;/s&gt;</c> and truncated to the model's limit.</summary>
    public long[] Encode(string text)
    {
        var raw = pieces.EncodeToIds(text);
        var length = Math.Min(raw.Count, MaxTokens - 2);
        var ids = new long[length + 2];

        ids[0] = Bos;
        for (var i = 0; i < length; i++)
        {
            ids[i + 1] = raw[i] == 0 ? Unknown : raw[i] + FairseqOffset;
        }

        ids[^1] = Eos;

        return ids;
    }
}
