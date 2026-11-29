# The embedding model

Text is embedded in process, with no external service (D3 of `add-semantic-expense-search`). The
model and tokenizer are pinned here, and every image and every test run uses exactly these bytes. If
any value below changes, the embedder's `Model` identity string has to change too, so that the
sweep re-embeds the ledger (D5).

| | |
| --- | --- |
| Model | [`intfloat/multilingual-e5-small`](https://huggingface.co/intfloat/multilingual-e5-small) |
| Revision | `614241f622f53c4eeff9890bdc4f31cfecc418b3` |
| Dimensions | 384 |
| Licence | MIT |

## Files

All files come from the repository's `onnx/` folder at the revision above:
`https://huggingface.co/intfloat/multilingual-e5-small/resolve/<revision>/onnx/<file>`.

| File | Bytes | SHA-256 |
| --- | --- | --- |
| `model_qint8_avx512_vnni.onnx` | 118 346 824 | `dd476dd0c2514e9b9be83aeb3853fac0763e0bdf4a71645407587d77c48a2d88` |
| `sentencepiece.bpe.model` | 5 069 051 | `cfc8146abe2a0488e9e2a0c56de7952f7c11ab059eca145a0a727afce0db2865` |

`tokenizer.json` (17 082 730 bytes, `0b44a9d7b51c3c62626640cda0e2c2f70fdacdc25bbbd68038369d14ebdf4c39`)
is **not** shipped. Only the Python reference script reads it, through `transformers`, as the source
of truth that the .NET tokenizer is compared against.

The int8 file is dynamically quantised. "avx512_vnni" names the instruction set it was tuned for. It
still runs on any x86-64 CPU, more slowly without VNNI, and produces the same output. The fp32
`model.onnx` (470 MB) is the fallback if quantisation turns out to cost too much accuracy.

## Inference

1. Prefix the text with `query: ` for a search term or `passage: ` for stored text. Callers never
   do this themselves (D3).
2. Tokenise with XLM-R SentencePiece, wrapped as `<s> … </s>` and truncated to 512 tokens.
3. Run the model. The inputs are `input_ids` and `attention_mask`; the output is
   `last_hidden_state`.
4. Take the mean over the tokens the attention mask keeps, then L2-normalise. Cosine similarity is
   then a dot product, which is what pgvector's `<=>` computes as a distance.
5. Always embed **one text per run**. The int8 model quantises activations with one scale per input
   tensor, so a text batched with others, or padded to their length, comes out up to 1.0e-2
   different from the same text alone. A stored vector would then depend on which other texts a
   sweep happened to embed with it. The integration suite asserts that batched and single calls
   agree.

## Tokenizer: `Microsoft.ML.Tokenizers` 3.0.0, no fallback needed (D9)

`SentencePieceTokenizer.Create(stream, false, false)` over `sentencepiece.bpe.model` reproduces the
Hugging Face ids for all 66 fixture cases, once they are mapped into the fairseq vocabulary that
XLM-R uses:

| SentencePiece id | Model id |
| --- | --- |
| `0` (`<unk>`) | `3` |
| `n` ≥ 3 | `n + 1` |
| — | `0` `<s>` first, `2` `</s>` last, `1` `<pad>` |

Without that mapping every id is off by one, and the model still returns a plausible vector for every
input, just the wrong one. That failure is what the fixture test exists to catch.

## The runtime version is part of the model's identity

Fed identical ids, ONNX Runtime 1.23.2 and 1.32.0 give vectors with a cosine similarity as low as
0.9966 to each other, because the int8 kernels changed between releases. That is close, but stored
vectors and query vectors would no longer come from the same function. So:

- The .NET package `Microsoft.ML.OnnxRuntime` and `onnxruntime` in
  [requirements.txt](../../scripts/embedding-reference/requirements.txt) are pinned to the **same
  version**, currently 1.32.0. With matching versions, the worst difference across the fixture is
  5.1e-7, the same with one thread or many.
- The embedder's `Model` string includes the runtime version. Upgrading ONNX Runtime is a re-embed,
  like changing the model (D5).
- Upgrading it also means regenerating the fixture, which is a one-line Docker run described in the
  script.

The fixture is generated in a container from
[scripts/embedding-reference/Dockerfile](../../scripts/embedding-reference/Dockerfile) and passed the
test there. The .NET side ran on Windows on a different machine, so OS and thread count do not
change the vectors. A CPU without VNNI takes a different kernel path and has not been measured.
If the fixture test fails only on CI, that is the first suspect.

## What is embedded: the normalised key (D2)

Measured on the fixture's strings ([scripts/embedding-reference](../../scripts/embedding-reference)):
11 query→line pairs labelled by hand ("coffee" → `KAFA BARCAFFE 200G`, "fuel" → `BENZIN BMB 95`, …),
ranking all 25 passages:

| Text embedded | Mean rank of the expected line | Worst | In top 3 |
| --- | --- | --- | --- |
| As printed (upper case, accents) | 4.55 | 21 | 8 / 11 |
| Lower case, accents kept | 2.64 | 5 | 9 / 11 |
| Lower case, unaccented (the key) | 2.55 | 5 | 9 / 11 |

Lower-casing is what matters. Upper-case receipt text is tokenised into fragments the model barely
recognises: "fuel" finds `BENZIN BMB 95` only once it reads `benzin bmb 95`. Removing accents
neither helps nor hurts measurably. So the embedded text is the normalised key itself, and one key
serves both grouping and embedding.

Quantisation costs almost nothing. Across the fixture, the cosine similarity between the int8 vector
and the fp32 sentence-transformers vector is at least 0.9954 (mean 0.9974).

Scores sit in a narrow band. Relevant and irrelevant passages both score between about 0.80 and
0.88, so a score is only meaningful compared with others in the same result list, never as a
threshold.
