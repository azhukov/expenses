# Proposal

## Why

An assistant answering spend questions over MCP ("how much did I spend on coffee in October?",
"what did I buy at the pharmacy?") can only list purchases by date and page through them itself.
Receipt lines are short, abbreviated Montenegrin text (`KAFA BARCAFFE 200G`), and categories and
merchants are named in a different language from the question. Neither substring nor trigram
matching links "coffee" to `KAFA` or "pharmacy" to `BENU`. Search by meaning is the missing
step between a spend question and the lines that answer it.

## What Changes

- Add a vector index to the database. The `pgvector` extension holds one embedding per distinct
  normalised text and embedding model. Its sources are expense descriptions, merchant names, the
  verbatim merchant text on purchases, and categories.
- Embed text locally, in process, with a multilingual model. This adds no external service and no
  API key.
- Embed in the background. A sweep embeds every text that has no vector for the current model.
  Recording a purchase never waits for an embedding and never fails because of one, and changing
  the model is a re-embed rather than a schema change.
- Add a new search over expenses that returns matches **grouped by description text**, each with a
  similarity score, line count, total amount and the categories in use, over an optional date
  range. The caller, normally an assistant, decides which groups count. There is no fixed
  similarity cutoff.
- Add a new search over categories that returns the categories nearest a query. Categories are
  seeded with short native-language synonyms so that English names match Montenegrin lines.
- Merchant search becomes **hybrid**: the existing accent- and typo-tolerant matching, combined
  with matching by meaning. A search for "pharmacy" now returns pharmacies, where before it
  returned nothing.
- Expose all three searches over both MCP and HTTP, as the rule that both interfaces behave the
  same requires.
- Local development and the integration suite run PostgreSQL from an image that ships pgvector.
  Production already has pgvector 0.8.7 available.

Not in this change: a spend-summary tool that totals spend by category, merchant or text (a
separate change), suggesting a category for new lines at confirmation (a follow-up that reuses
these vectors), and any search UI in the browser client.

## Capabilities

### New Capabilities

- `ledger-search`: finding expenses and categories by meaning. This covers the embedding index and
  what it is built from, background embedding and its relationship to recording, expense search
  grouped by description, and category search.

### Modified Capabilities

- `reference-data`: merchant search also matches by meaning, alongside the existing tolerance for
  accents and character-level differences. Categories carry seeded synonyms that are used for
  matching only and are never displayed.
- `api-surface`: the MCP tool surface and the HTTP interface gain expense and category search.

## Impact

- **Database**: a new migration enables `vector`, adds the embeddings table with an HNSW cosine
  index, and adds the category synonym seed. `BE/db/schema.md` is updated.
- **Infrastructure**: an ONNX Runtime embedder, a tokenizer, and the model file shipped in the API
  and MCP images. The sweep runs in exactly one host, the API, just as only the API migrates.
- **Application**: a new embedding port, the search services, and an extended merchant search.
- **Interfaces**: new MCP tools `search_expenses` and `search_categories`, a changed
  `search_merchants`, and matching HTTP endpoints.
- **Containers and tests**: `docker-compose.yml` and the Testcontainers fixtures move from
  `postgres:17-alpine` to a pgvector image, and CI needs the model file available.
- **Runtime cost**: about 200–300 MB more resident memory in each host that loads the model, and a
  larger image.
- **Dependencies**: `Microsoft.ML.OnnxRuntime` and `Microsoft.ML.Tokenizers`. No pgvector client
  package: the vector table is reached only through SQL.
