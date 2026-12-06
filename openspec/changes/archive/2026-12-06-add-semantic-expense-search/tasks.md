# Tasks

## 1. Tokenizer and model spike (D9) — no behaviour, exempt from test-first

- [x] 1.1 Pin a `multilingual-e5-small` revision and record its SHA, the int8 ONNX file and the SentencePiece model with their SHA-256 values in `BE/Expenses.Infrastructure/Embedding/MODEL.md`. Verify by downloading both files and checking that the hashes match.
- [x] 1.2 Write a Python reference script under `BE/scripts/embedding-reference/` (`transformers` + `sentence-transformers`, same revision). It emits token ids and vectors for a fixed set of about 30 receipt strings: Montenegrin lines, abbreviations, brand names, merchant names and English queries, each in its `query: ` or `passage: ` form. Commit the output as `tests/Expenses.Integration.Tests/Embedding/reference-vectors.json`. Verify by running the script twice and getting byte-identical output.
- [x] 1.3 In a throwaway console project (not committed), reproduce the token ids with `Microsoft.ML.Tokenizers` and the vectors with ONNX Runtime plus mean pooling and L2 normalisation. Verify that all ids are equal and every vector is within 1e-4. If the ids differ, switch to the `onnxruntime-extensions` SentencePiece operator and say so in `MODEL.md`.
- [x] 1.4 Using the same fixture, compare accented and unaccented embedded text (D2) on a handful of query→line pairs. Record the result and the chosen variant in `MODEL.md`. Verify by checking that the note names the variant and the numbers.

## 2. Database image, packages and model delivery — scaffolding, exempt from test-first

- [x] 2.1 Change `postgres:17-alpine` to `pgvector/pgvector:pg17` in `docker-compose.yml`, `docker-compose.e2e.yml` (if it names an image), `Harness/PostgresFixture.cs` and `Api/HealthTests.cs`. Verify with `docker compose down -v && docker compose up -d postgres` followed by the existing provisioning and collation integration tests, which must pass unchanged.
- [x] 2.2 Add `Microsoft.ML.OnnxRuntime` and `Microsoft.ML.Tokenizers` to `Expenses.Infrastructure`. `Pgvector.EntityFrameworkCore` was added and later removed in 4.2, because the vector table is reached only through SQL. Verify with `dotnet build BE/Expenses.sln` and no new warnings.
- [x] 2.3 Add a model-download build stage to `Expenses.Api/Dockerfile` and `Expenses.Mcp/Dockerfile` that fetches the pinned files, checks their SHA-256 and copies them to a fixed path. Set `Embedding__ModelPath` in the image (`ENV`) rather than in compose, so that Railway finds the model too. Verify that `docker compose build` succeeds and that the files exist in both images.
- [ ] 2.4 Make the model files available to the integration suite in CI with a cached download keyed on the revision, and locally through a script that `test-be.sh` calls. Verify by checking that the CI workflow run log shows a cache hit on the second run.

## 3. The embedder

- [x] 3.0 Write the failing tests:
  - an integration test asserting that the ONNX embedder reproduces `reference-vectors.json` with vectors within 1e-4. Ids are checked indirectly, because the tokenizer is internal and a wrong id cannot land within that tolerance. Batched and single-text embedding must agree;
  - an integration test that a missing model path yields an embedder reporting itself unavailable rather than throwing;
  - a unit test that the fake embedder used by `Application.Tests` gives a higher cosine score to texts sharing words.

  Run them and verify that they fail because the types do not exist.
- [x] 3.1 Add the Application port `IEmbedder` (`Model`, `IsAvailable`, `EmbedQueries`, `EmbedDocuments`) and the deterministic fake in the test project. Verify that the fake-embedder unit test passes.
- [x] 3.2 Implement the ONNX embedder in Infrastructure. It uses a single shared session, applies the e5 prefixes internally, and does mean pooling and L2 normalisation. Its `Model` string carries the revision and quantisation. Register it in `ExpensesInfrastructure.cs`, bound to `Embedding:ModelPath`. Verify that the fixture test passes.
- [x] 3.3 Implement unavailability when the model files are missing, with one warning at startup. Verify that the missing-model test passes.

## 4. Schema and category synonyms

- [x] 4.0 Write the failing integration tests from the `reference-data` scenarios "Seeded categories have synonyms", "Synonyms are not displayed", "A synonym is not a code" and "Reseeding keeps the synonyms". Run them and verify that they fail because there is no synonyms column.
- [x] 4.1 Add `Category.Synonyms` (nullable, never mapped to any view or DTO). Add synonyms to every row of `CategorySeed`, in Montenegrin, about 4–8 words each. Verify with the domain unit tests that existing seed behaviour is unchanged.
- [x] 4.2 Generate the migration (exempt: generated). It enables `vector` and adds `categories.synonyms`. `text_embeddings (text_key, model, embedding vector(384), embedded_at)`, with its composite primary key and HNSW cosine index, is hand-written SQL in the same migration and kept outside the EF model, because Npgsql maps `vector` only through a plugin every context would need. Synonyms are filled by `CategorySeed` on every run, not by the migration, so databases seeded earlier gain them too. Verify that the 4.0 tests pass and that the migration's `Down` reverts cleanly in a scratch database.
- [x] 4.3 Update `BE/db/schema.md`: the new table, the column, the extension, a "Semantic search" section beside "Fuzzy search", and the note that `text_embeddings` has no foreign keys and why (D1). Verify by checking that the ER diagram and the migration name in the header match the snapshot.

## 5. Normalisation and the embedding sweep

- [x] 5.0 Write the failing tests:
  - "Two spellings form one group": the normalised key collapses case, accents and spacing, and the stored text is unchanged;
  - "A purchase is recorded while meaning search is unavailable";
  - "A new line becomes searchable by meaning": after one sweep pass, a `text_embeddings` row exists for the line's key under the current model;
  - a sweep pass embeds missing keys from all four sources (expense descriptions, merchant names, `merchant_raw`, category documents), embeds nothing on a second pass, re-embeds a renamed category, and replaces rows for an older model.

  Run them and verify that they fail because no sweep exists.
- [x] 5.1 Implement the SQL normalisation expression once (lower, `unaccent`, trim, collapse whitespace), shared by the sweep and every search. Implement the category document form `<name> (<parent name>): <synonyms>` (D6). Verify that the normalisation and document tests pass.
- [x] 5.2 Implement `EmbeddingSweep` as a hosted service in the API host only. On each pass it collects the missing keys for `IEmbedder.Model`, embeds them in batches, upserts them, and then deletes rows for other models. When the embedder is unavailable it skips the pass. The interval is configurable. Verify that the sweep tests pass and that `RecordPurchase` and the confirm flow reference no embedding code.
- [x] 5.3 Document the sweep in `BE/ARCHITECTURE.md`, next to `OrphanCaptureSweep`, and its settings in `BE/README.md`. Verify by checking that both name the setting keys as configured.

## 6. Expense search

- [x] 6.0 Write the failing tests from the `ledger-search` scenarios:
  - in `Application.Tests` with the fake embedder: "An empty query", "The default size", "A size out of bounds", "An inverted range is rejected";
  - in `Integration.Tests` with the real embedder: "A question in English finds a line printed in Montenegrin", "An abbreviation is still found by spelling", "A repeated product is one group", "Groups are ranked by relevance", "Totals cover only the requested range", "A new line is found by spelling before that".

  Run them and verify that each fails for want of the search.
- [x] 6.1 Add `ExpenseSearchService.SearchGroups(query, from?, to?, limit?)` in Application, with the validation and new stable error codes. Verify that the `Application.Tests` validation tests pass.
- [x] 6.2 Implement the repository query. Vector and trigram candidates are fused by RRF (D7), the date range is applied before grouping by `text_key`, and each group carries its most frequent original spelling, cosine score, count, total, category codes and first and last dates. Verify that the integration tests from 6.0 pass.
- [x] 6.3 Make the search fall back to spelling alone when the embedder is unavailable. Covers the scenario "Searching without meaning search": its test is written first and must be seen to fail. Verify that it passes.

## 7. Lines behind chosen groups

- [x] 7.0 Write the failing tests from "Lines for a chosen group" (integration) and "No texts named" (Application). Run them and verify that they fail.
- [x] 7.1 Implement `ExpenseSearchService.Lines(texts, from?, to?)`, matching on the normalised key and returning purchase, date, merchant, amount, quantity, unit and category. Verify that the 7.0 tests pass.

## 8. Category search

- [x] 8.0 Write the failing tests from "A product word finds its category", "Retired categories are left out" and the category case of "An empty query". Run them and verify that they fail.
- [x] 8.1 Implement `CategorySearch(query, includeInactive)` with the hybrid ranking over category documents, returning code, name, parent code and score. Verify that the 8.0 tests pass.

## 9. Hybrid merchant search

- [x] 9.0 Write the failing integration tests from "A kind of shop finds its merchants" and "An unmatched merchant is found by meaning". Run the existing merchant search tests too and confirm they still pass. Verify that the two new tests fail.
- [x] 9.1 Extend `MerchantRepository.Search` with vector candidates over merchant names and `merchant_raw`, fused by RRF with the existing `ILIKE`/`unaccent` matches. Leave the `MerchantMatch` shape as it is, apart from an added score. Verify that all merchant search tests pass, old and new.

## 10. Readiness reports degradation

- [x] 10.0 Write the failing integration test "Readiness reports the degradation": with no model path, `/health/ready` answers healthy and names meaning search as unavailable. Run it and verify that it fails.
- [x] 10.1 Add an embedding health check that reports `Degraded` when the model is unavailable, tagged for readiness. Verify that the test passes and that the existing health tests still pass.

## 11. Interfaces

- [x] 11.0 Write the failing tests:
  - "Searching expenses over MCP", "Searching expenses over HTTP", "Retrieving lines over both interfaces", "Searching categories over both interfaces" and "A rejected search is rejected the same way", as `CrossAdapterTests` cases;
  - "Tool descriptions guide the judgement", against the MCP tool listing.

  Run them and verify that they fail.
- [x] 11.1 Add the MCP tools `search_expenses` (a query with an optional range and limit, or `texts` for lines) and `search_categories`, with descriptions that say scores compare only within one answer and that the caller judges relevance. Update the description of `search_merchants`. Verify that the MCP-side tests pass.
- [x] 11.2 Add the HTTP endpoints `GET /expenses/search`, `GET /expenses/lines` and `GET /categories/search`, with OpenAPI summaries. Verify that the HTTP-side and cross-adapter tests pass.
- [x] 11.3 Update `BE/Expenses.Mcp/README.md` (the tool surface) and `Expenses.Api.http` (sample requests). Verify that each sample request in the `.http` file returns 200 against a local stack.

## 12. Integration check

- [x] 12.1 Run `./test-be.sh` and verify that every BE suite passes, reporting the counts from its output.
- [x] 12.2 Run the `be-editorconfig-fix` workflow, or `dotnet build` with warnings as errors, and verify that there are no style or analyzer diagnostics.
- [ ] 12.3 Against a local stack seeded with real receipts, ask the MCP host "how much did I spend on coffee in October" through an assistant. Verify that the answer is built from `search_expenses` groups, and record the transcript excerpt in the PR description.
- [ ] 12.4 Check the memory use of the API container at rest after one sweep (`docker stats`). Verify that it is within the Railway service limit before deploying.

## Workflow follow-up

- Deploy the API to Railway and confirm the first sweep ran, by counting `text_embeddings` rows against distinct texts.
- Archive the change once it is reviewed and merged.
