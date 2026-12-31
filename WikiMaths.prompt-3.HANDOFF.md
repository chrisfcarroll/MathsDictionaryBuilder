# WikiMaths — Session Handoff

## 1. Project Snapshot

- **Repository:** `https://github.com/chrisfcarroll/MathsDictionaryBuilder.git`
- **Branch / HEAD:** `main` at `2af4ac3` (`origin/main` up to date)
- **Runtime / Toolchain:** .NET 10 (`net10.0`, NativeAOT-compatible, zero-reflection JSON via `System.Text.Json` source generation)
- **Status:** Clean build (**0 warnings, 0 errors** in Debug & Release), **102 / 102 tests passing**, local dual SQLite databases (`data/wikimaths.db`, `data2/wikimaths.db`, gitignored) populated with a verified 25-term sample crawl in exact parity.
- **Specification & Prompt History:**
  - `WikiMaths.spec.md` — Original hexagonal architecture, dual SQLite, Wikipedia API, CLI, logging, and testing specification.
  - `WikiMaths.prompt-2.md` — Expanded taxonomy, pluggable local NN/LLM page classifier, `OtherTopic` / `Person` / `Publication` / `Irrelevancy` entities.
  - `WikiMaths.prompt-3.md` — British English rename (`Maths` not `Math`), dual informal/formal definitions (`DefinitionForm`), `InformalMathsObject` / `DefinedMathsObject` / `AxiomatisedStructure` distinction.

---

## 2. Solution & Directory Layout

Flattened `.slnx` solution (`WikiMaths.slnx`) with no `src/` or `test/` wrapper levels:

```text
WikiMaths.slnx
Directory.Build.props
README.md
WikiMaths/
  Models/                      # Domain records, enums (PageKind, TermKind, DefinitionForm, MathsTerm hierarchy, config, bookmark)
  Ports/Primary/               # IDictionaryBuilder
  Ports/Secondary/             # IMathsDictionaryStore, IPageClassifier, IProgressObserver, IRateLimiter, IWikipediaGateway
  Roles/                       # DictionaryBuilderRole, MathsAreaExtractor, MathsTermClassifier, MathsTermExtractor,
                               # DomainEntityExtractor, WikipediaHtmlParser
  ExternalRequiredAdapters/
    Classification/            # HeuristicPageClassifierAdapter, OnnxGliClassPageClassifierAdapter, HuggingFaceBpeTokenizer,
                               # LocalLlmHttpPageClassifierAdapter, FallbackPageClassifierAdapter, PageClassifierFactory, PageFeatureBuilder
    Logging/                   # SerilogConfigurationFactory (rolling flat file; see §5)
    Sqlite/                    # SqliteMathsDictionaryStore, DualSqliteMathsDictionaryAdapter
    Wikipedia/                 # WikipediaApiAdapter, WikipediaApiJsonContext, WikipediaRateLimiter
WikiMaths.Cli/                 # Primary CLI adapter (zero-reflection arg parser, config loader, 5-line ANSI progress, wikimaths.json)
WikiMaths.Tests/               # xUnit + Shouldly tests (102 tests), 23 real scraped Wikipedia JSON fixtures, test adapters
```

---

## 3. Domain Model & Taxonomy

### `PageKind` (12 classes) & `TermKind` (7 maths-term classes)
- **Maths terms (`IsMathsTerm == true`):**
  1. `InformalMathsObject` → `TermKind.InformalObject` (e.g., *Number* — intuitive/informal concept without a single formal definition)
  2. `DefinedMathsObject` → `TermKind.DefinedObject` (e.g., *Prime number*, *Euclidean space* — formally defined object)
  3. `AxiomatisedStructure` → `TermKind.AxiomatisedStructure` (e.g., *Set*, *Natural number*, *Integer*, *Real number*, *Group*, *Ring*, *Field*, *Vector space*, *Metric space* — defined/characterised by axioms)
  4. `MathsOperation` → `TermKind.Operation`
  5. `MathsProperty` → `TermKind.Property`
  6. `MathsRelationship` → `TermKind.Relationship`
  7. `MathsTheorem` → `TermKind.Theorem`
- **Non-term Wikipedia pages:** `Area`, `Person`, `Publication`, `OtherTopic`, `Irrelevancy`.

### Dual Definitions & Axioms
- `MathsTerm` stores both `InformalDefinition` / `MarkdownInformalDefinition` and `FormalDefinition` / `MarkdownFormalDefinition`, plus `DefinitionForm` (`InformalOnly`, `Formal`, `Axiomatised`, `FormalAndAxiomatised`), `Axioms` / `MarkdownAxioms`, and `Operations` / `MarkdownOperations`.
- When `informal_definition` would be verbatim identical to a lead-derived `formal_definition`, `informal_definition` is left blank to avoid duplication.
- Classifier and extractor share `MathsTermExtractor.HasFormalDefinition(page)` so classification and extraction cannot contradict each other.

---

## 4. Classification & Extraction Pipeline

Configured in `WikiMaths.Cli/wikimaths.json` (`classifier.provider`):

1. **`Heuristic` (current default):** Rule-based `HeuristicPageClassifierAdapter` + `MathsTermClassifier`. Runs anywhere with zero external model files.
2. **`OnnxGliClass`:** `OnnxGliClassPageClassifierAdapter` + custom pure-C# `HuggingFaceBpeTokenizer` targeting `knowledgator/gliclass-modern-base-v2.0-init` (`model-int8-quantized.onnx`), wrapped by `FallbackPageClassifierAdapter`.
   - **Important note:** Compiles cleanly with AOT analyzers, and unit tests cover tokenizer/adapter wiring, **but live ONNX inference was NOT executed in the prior dev container** because the host was Alpine Linux (`linux-musl-arm64`) and `Microsoft.ML.OnnxRuntime` 1.32.0 only ships glibc binaries. In a standard Debian/Ubuntu glibc cloud sandbox, live `OnnxGliClass` inference can now be tested directly.
3. **`LocalLlm`:** `LocalLlmHttpPageClassifierAdapter` calling an OpenAI-compatible local endpoint (e.g., Ollama / `llama-server`, default `http://localhost:11434/v1/chat/completions`, `qwen2.5:7b`), also wrapped by `FallbackPageClassifierAdapter`.

---

## 5. Storage, Logging & Operational Notes

- **Dual SQLite persistence:** `DualSqliteMathsDictionaryAdapter` writes in lockstep to `data/wikimaths.db` and `data2/wikimaths.db`.
  - Last verified 25-term sample crawl (identical in both DBs): `maths_terms=25` (`AxiomatisedStructure=7`, `DefinedObject=8`, `InformalObject=6`, `Relationship=1`, `Theorem=3`), `maths_areas=19`, `maths_people=9`, `maths_publications=1`, `other_topics=3`, `irrelevancies=7`, `person_relations=671`, `crawl_bookmark=1`.
  - Note: `data/.idea` may exist locally for JetBrains tooling — never delete `data/.idea`.
- **SQLite NuGet pin:** `SQLitePCLRaw.bundle_e_sqlite3` is pinned to `2.1.14` to avoid `NU1903` vulnerability warnings.
- **Logging:** Uses `Serilog` `4.4.2` + `Serilog.Sinks.File` `8.0.0` (rolling flat file in `logs/wikimaths-.log`). `Serilog.Sinks.SQLite` 7.0.0 was audited and rejected due to reflection-based `JsonSerializer.Serialize` (incompatible with .NET 10 NativeAOT) and missing reproducible-build provenance.
- **Security:** `ConfigLoader` explicitly rejects plaintext passwords in `wikimaths.json`.
- **CLI UX:** 5-line ANSI progress display (`ConsoleProgressDisplay`), graceful Ctrl-C bookmark save to `crawl_bookmark` with trailing blank line.

---

## 6. Build, Test & Run

```bash
# Build (Debug & Release)
dotnet build WikiMaths.slnx
dotnet build WikiMaths.slnx -c Release

# Full test suite (102 tests; live Wikipedia integration tests are budgeted to <= 20 API calls)
dotnet test WikiMaths.slnx

# Run a small bounded crawl
dotnet run --project WikiMaths.Cli -- --config WikiMaths.Cli/wikimaths.json --max-terms 25
```

*(If `.NET 10` SDK is not preinstalled in the cloud sandbox, install it via `/env-setup` or the dotnet install script.)*

---

## 7. Recent Fixes Already Landed (`30195e4` / `2af4ac3`)

- Renamed `Structure` → `AxiomatisedStructure` covering sets, number systems, and algebraic/geometric structures.
- Fixed `Vector space` axiom extraction (skips operation-definition lists before the 8-axiom table).
- Fixed `Field (mathematics)` axiom extraction (inspects formal child subsections while skipping `History` / `Motivation` / `Informal`).
- Fixed `Real number` axiom extraction (`Axiomatic approach` heading + plural `Formal definitions`).
- Fixed `Integer` misclassification as `Irrelevancy`.
- Canonicalised `MathsArea.Key` to `MainArticleTitle ?? Name` and merged duplicate `BaseTerms`.
- Filtered noisy institutions/awards/titles/languages out of `person_relations`.
- Improved `WikipediaHtmlParser`: MathML `<mfrac>` renders as `p/q`, and IPA pronunciation parentheticals are stripped.

---

## 8. Open Questions & Likely Next Steps

1. **Test `OnnxGliClass` live on glibc:** Download `knowledgator/gliclass-modern-base-v2.0-init` (`model-int8-quantized.onnx` + `tokenizer.json`) in a glibc Linux environment and benchmark its classification accuracy vs `HeuristicPageClassifierAdapter` on the 23 fixtures and real crawls.
2. **Neural extraction vs regexes for Wikipedia page sections:** The user asked whether regexes in `MathsTermExtractor` / `DomainEntityExtractor` should be supplemented or replaced with a small locally loadable neural model (e.g., extractive QA / span-extraction / small local SLM) to reliably isolate formal definitions, informal glosses, and axioms from messy Wikipedia HTML.
3. **Scale-up crawl & DB quality audit:** Run larger crawls (e.g., 100–500+ terms), inspect misclassifications, missing axioms, and `person_relations` quality, and expand `WikiMaths.Tests/Fixtures/` for any new edge cases.
4. **WASM / browser deployment considerations:** User previously asked about model size, memory footprint, and running locally in WebAssembly.

---

## 9. Working Conventions (Follow Strictly)

- **British English (`Maths`, not `Math`)** everywhere in domain code, file names, DB schemas, and prose (except `System.Math` and verbatim Wikipedia titles/URLs).
- **Comments & Commits** follow [Chris Carroll's Comment & Commit Style](https://gist.github.com/chrisfcarroll/eee7257e4c301b8f9e5f6f6599f0f250#file-commentandcommitstyle-md):
  - Less is more for comments; never comment on change history; only document non-obvious invariants or business rules.
  - Commit format: `<type>:<filescope>:optional-very-brief-clarification` (aim ≤ 80 chars, max 120 chars); omit test files from `<filescope>` when committed alongside matching production code; **never include LLM/agent attribution in commit messages**.
- **Wikipedia politeness:** Keep rate limiting (`minRequestIntervalMs >= 1000`, `maxConcurrentRequests = 1`) and keep live integration tests strictly within the `<= 20` API-call budget.
