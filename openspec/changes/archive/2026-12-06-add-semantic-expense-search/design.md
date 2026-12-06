# Design

## Context

See proposal.md for motivation. The constraints that shape the approach:

- **PostgreSQL 17 with ICU `und` collation, provisioned by `BE/db/init`** (D13). `pg_trgm` and
  `unaccent` are already enabled, with trigram GIN indexes on `expenses.description`,
  `merchants.name` and `purchases.merchant_raw`. Production on Railway reports `vector` 0.8.7 in
  `pg_available_extensions`. Local development and the integration suite use
  `postgres:17-alpine`, which does not ship pgvector. The image is named in `docker-compose.yml`,
  `Harness/PostgresFixture.cs` and `Api/HealthTests.cs`.
- **One Application layer, two front doors** (D1). Every rule lives in Application. Infrastructure
  implements ports and is registered in one place.
- **No queues** (D28). The only background job today is `OrphanCaptureSweep`, and it decides one
  thing.
- **Only the API migrates** (D15). On Railway the API is the only backend host; the MCP host runs
  locally.
- **Text is short, abbreviated, upper-case Montenegrin**, while category names are English. The
  data is small: a household buys a few hundred distinct products, repeatedly.

## Goals / Non-Goals

**Goals:**

- Recording a purchase stays exactly as fast and as reliable as it is now. Embedding is never on
  that path.
- The behaviour is the same with or without network access: no embedding service, no key.
- Search results are compact and leave the judgement to the caller. They are ranked candidates,
  never a threshold the backend has decided.
- Changing the embedding model never needs a schema migration.

**Non-Goals:**

- Approximate-search tuning. At this data size, HNSW defaults or even an exact scan are fine.
- Natural-language query parsing, such as reading dates out of a query. The assistant passes
  dates as arguments.
- Ranking across kinds, so that expenses, merchants and categories in a single list. Each search is
  its own tool.

## Decisions

### D1. One embeddings table keyed by normalised text and model

```
text_embeddings
  text_key   text          -- normalised text; PK part 1
  model      varchar(64)   -- embedder identity incl. revision; PK part 2
  embedding  vector(384)
  embedded_at timestamp
  HNSW (embedding vector_cosine_ops)
```

The vector for a string is the same whichever table the string came from. Expense descriptions,
merchant names, `merchant_raw` and category documents (D6) therefore all resolve through the same
`text_key`, and each search joins from its own source table. There is no foreign key, no kind
column, and no cascade. Deleting a purchase leaves a vector that something else may still use,
and a vector nothing refers to is inert, like an unreferenced receipt file (D11).

The table is outside the EF model and is created by hand-written SQL in its migration. Npgsql maps a
`vector` column only through the pgvector plugin, which every context in the suite would then need,
and nothing reaches the table except SQL that the sweep and the searches write themselves. Writes pass
a `real[]` parameter, which PostgreSQL casts to `vector` on assignment. Comparisons cast their
parameter explicitly. So there is no `Pgvector` package at all.

*Alternatives:* a `vector` column on `expenses`, `merchants` and `categories`. That embeds the
same product hundreds of times, ties re-embedding to row updates, and spreads model-version
handling over three tables. A separate table per kind duplicates the sweep and the index for no
gain.

### D2. Normalisation of the key

`text_key` = lower case, `unaccent`, trimmed, with internal whitespace collapsed. It is computed in
SQL, using the same `unaccent` the trigram search already depends on, so the sweep, the searches
and the joins cannot disagree about it. The text that is embedded is the key itself, not the
original. This means `Kafa Barcaffe` and `KAFA BARCAFFE` group together, and the stored rows keep
their original text.

Diacritics are lost in the embedded text (`ČOKOLADA` becomes `cokolada`). Multilingual models see
unaccented Latin-script Serbo-Croatian constantly, and grouping by a key that keeps accents would
split groups that people treat as one. *Alternative:* keep accents in the embedded text and
normalise only the grouping key. That means two keys per text, and the spike (D9) can show whether
it is worth it.

### D3. Local ONNX embedder behind an Application port

`IEmbedder.EmbedQueries(texts)` / `EmbedDocuments(texts)`, plus a `Model` identity string. The
Infrastructure implementation runs `multilingual-e5-small` (int8 quantised, 384 dimensions) on
ONNX Runtime: XLM-R SentencePiece tokenisation, then the model, then mean pooling over the
attention mask, then L2 normalisation. The `query: ` / `passage: ` prefixes that e5 needs are
applied **inside** the implementation. Callers say which side they are embedding, never how.

The `Model` string includes the pinned Hugging Face revision and the ONNX Runtime version, for
example `multilingual-e5-small@<sha>-int8-ort1.32.0`. Changing the model, its quantisation or the
runtime changes the string, and that is the only signal the sweep needs. The spike found that two
runtime releases give vectors that differ (cosine similarity 0.9966 to each other) for the same
ids, so the runtime version cannot be left out.

Unit tests use a deterministic fake embedder, for example a hash-seeded vector per token so that
shared words give similar vectors. Integration tests run the real model, because the tokenizer
is where a silent fault would hide.

*Alternatives:* Voyage or OpenAI APIs. These give better quality on paper, but they bring a key,
a network failure mode, cost, and tests that cannot run the real path. At a few hundred texts the
quality gain does not pay for those. `paraphrase-multilingual-MiniLM-L12-v2` is the fallback model
if e5 disappoints in the spike, and it uses the same tokenizer family, so nothing else moves.

### D4. The model file is baked into the images

A build stage downloads the ONNX file and the SentencePiece model at a pinned revision, checks
their SHA-256, and copies them into the API and MCP images. The path is configured as
`Embedding__ModelPath`. If the files are missing at startup, embedding is disabled. Searches then
fall back to text-only matching, and the readiness check reports the degraded state but does not
fail. This follows the empty-key pattern of D32.

CI caches the same download for the integration suite.

*Alternative:* download at first start into a volume. That brings back the runtime network
dependency that choosing local was meant to remove, and Railway volumes are per-service setup.

### D5. Embedding happens in a sweep, never on the write path

`EmbeddingSweep` runs in the API host only, mirroring D15. It runs at startup and then on a short
interval. On each pass it:

1. collects the distinct `text_key`s across all sources that have no row for the current
   `IEmbedder.Model`;
2. embeds them in batches;
3. upserts the results.

That is the whole job. "Missing for the current model" is the only decision, so backfill, a model
swap and a crash part-way through are all the same case. Rows for an older model are deleted once
nothing is missing for the current one.

*As built:* both hosts register the sweep through the one composition root (D1), and it runs only
where `Embedding:Sweep:Enabled` is true, which only the API's `appsettings.json` sets. The interval is
`Embedding:Sweep:Interval`, one minute by default. The query side keys and embeds the search term
inside the Infrastructure search adapters, through the same `search_key` SQL function as stored text,
so the Application search service validates and delegates and needs no embedder of its own.

The MCP host loads the model for **queries only**. Locally, a purchase recorded over MCP is
embedded by the API's next pass. If the API isn't running, a search still finds the purchase
through trigram matching (D7), just not by meaning, which is acceptable.

*Alternative:* embed synchronously in `RecordPurchase`, as a best effort. That adds about
10–50 ms and a new failure path to every write, and the sweep would still be needed for backfill.
The specs say a line is findable by meaning *eventually*, not immediately.

### D6. Category documents and synonyms

A category is embedded as one document: `<name> (<parent name>): <synonyms>`, for example
`Dairy and eggs (Groceries): mlijeko, jogurt, sir, jaja, kajmak`. Synonyms are a new nullable
`categories.synonyms` text column. It is seeded for every system category and never displayed. No
interface edits it in this change, and user-created categories have none: their name still embeds.
An edit operation can be added later without changing anything here. Renaming a category or editing its synonyms changes its document text and
therefore its `text_key`, so the sweep re-embeds it without any special handling.

*Alternative:* embed the name alone and rely on the model being multilingual. That is fine for
"Dairy", weak for "Snacks and confectionery" against `SMOKI` or `NAPOLITANKE`. The seed costs one
line per category.

### D7. Hybrid ranking with reciprocal rank fusion

Each search runs two candidate queries in one round trip:

- vector: `ORDER BY embedding <=> :q LIMIT k`
- text: the existing `unaccent` + trigram match on the same source

The two lists are merged with reciprocal rank fusion (`1/(60+rank)`, summed). The result shows
cosine similarity as `score` so that the caller can judge it, along with whether the item also
matched as text. RRF orders the results but is not reported as a number, because its scale means
nothing to a reader.

Trigram matching covers what embeddings miss: abbreviations (`JOG.`), brand names the model has
never seen, and the time before the sweep has run.

### D8. Expense search returns groups, not rows

`search_expenses(query, from?, to?, limit = 20)` ranks distinct `text_key`s that appear on
expenses in the range. For each group it returns:

- a representative original description (the most frequent spelling);
- `score`;
- the line count and total amount in the range;
- the category codes in use;
- the first and last occurrence dates.

Lines are fetched by a follow-up call with the chosen texts (`search_expenses` with `texts: [...]`
returns lines) or through the existing purchase retrieval.

Category search returns at most 10 categories, a fixed size: the taxonomy is a few dozen rows.

Groups keep the response to about 20 rows whatever the ledger's size. They also show the assistant
how the ledger actually spells a product, and the totals answer most spend questions directly. The
date range filters lines before grouping, so totals always cover the requested period.

### D9. The tokenizer is proven before anything depends on it

The first implementation task is a spike that produces no behaviour. It tokenises and embeds a fixed
set of Montenegrin receipt strings in .NET and compares the token ids, and the vectors to within
1e-4, with the Python reference (`transformers` + `sentence-transformers`) for the same model
revision. The reference outputs are committed as a fixture, and an integration test asserts against
them from then on.

If `Microsoft.ML.Tokenizers` cannot reproduce XLM-R Unigram ids, the fallback is the SentencePiece
custom operator from `onnxruntime-extensions`, folded into the ONNX graph, so that tokenisation runs
inside the runtime.

*Outcome:* `Microsoft.ML.Tokenizers` 3.0.0 matches every id once they are mapped into the fairseq
vocabulary, so no fallback is needed. The reference script runs in a pinned container whose
`onnxruntime` matches the .NET package, and with matching versions the vectors agree to 5e-7. See
`Expenses.Infrastructure/Embedding/MODEL.md`.

## Risks / Trade-offs

- **[Tokenizer mismatch gives plausible but wrong vectors]** → D9's fixture comparison, kept as a
  permanent integration test, not a one-off check.
- **[int8 vectors depend on what shares their input tensor]** → found while implementing: batching
  or padding changes a vector by up to 1e-2. The embedder runs one text per inference, which keeps
  every vector a function of its own text alone. A whole-ledger backfill still takes seconds.
- **[Memory: ~200–300 MB per host for ONNX Runtime and the model]** → int8 quantisation and a
  single shared `InferenceSession`. Check the Railway service's memory limit before deploying. If
  it is too tight, the model is the one thing to shrink.
- **[Image size grows by ~120 MB]** → it sits in a layer that changes only when the model revision
  changes, so ordinary rebuilds don't download it again.
- **[A fresh line is not findable by meaning until the next sweep]** → trigram matching still finds
  it. The interval is short, and the specs state the eventual guarantee explicitly.
- **[Unaccenting before embedding may lose meaning]** → D2 makes this a single switch inside the
  embedder's input. The spike measures both variants on the fixture set.
- **[Cosine scores from e5 sit in a narrow band (about 0.7–0.9), so they look more similar than
  they are]** → scores are only compared within one result list, and the ranking comes from RRF.
  The tool description tells the assistant to judge relevance by the text, not the absolute score.
- **[`search_merchants` changes behaviour for existing callers]** → the existing scenarios still
  hold, because a text match is still returned. The new results are additions, so it is a spec
  delta but nothing breaks.

## Migration Plan

1. Switch local and test images to `pgvector/pgvector:pg17`. Check that `db/init` provisioning and
   the startup collation assertion pass unchanged on that Debian-based image. Existing local
   volumes keep working: same major version, and the extension is added by migration.
2. Migration: `CREATE EXTENSION IF NOT EXISTS vector`, the `text_embeddings` table and HNSW index,
   the `categories.synonyms` column, and the synonym seed. Nothing else changes, so rollback means
   dropping the table and the column.
3. Deploy the API to Railway. It migrates (D15), loads the model, and the first sweep embeds the
   whole existing ledger, a few hundred texts in seconds.
4. Until that sweep finishes, searches are text-only. Nothing waits on it.

## Open Questions

- The sweep interval and batch size. Somewhere between 30 s and 5 min. This can be tuned after
  deploying without changing the approach.
- Whether old-model rows are deleted at once or kept for one release to allow a quick rollback.
  Either works with D5.
