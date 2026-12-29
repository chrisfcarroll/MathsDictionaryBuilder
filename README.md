# WikiMaths

A .NET 10 (NativeAOT-compatible) hexagonal application that incrementally builds a locally stored SQLite dictionary of mathematical areas, terms, people, publications, and related topics from Wikipedia.

## Domain Taxonomy

- **`MathTerm`** (abstract) subclassed into:
  - `MathObject` — mathematical nouns (set, number, integer, group, ring, field, vector space, manifold)
  - `MathOperation` — operations, functions, operators, transforms, algorithms (binary operation, addition, Fourier transform)
  - `MathProperty` — mathematical adjectives / unary predicates (associative, open, closed, continuous, compact)
  - `MathRelationship` — relations mapping objects to truth values (equality, partial order, equivalence relation, isomorphism)
  - `MathTheorem` — statements about mathematical terms (theorems, lemmas, conjectures, identities, inequalities, named proofs)
- **`MathArea`** — branches and subfields of mathematics (number theory, algebraic geometry, category theory)
- **`MathPerson`** — mathematicians, recording links to related mathematical domain objects (`math_people` + `person_relations`)
- **`MathPublication`** — mathematical books, treatises, and journals
- **`OtherMathTopic`** — historical, philosophical, or general math topics (halts recursion by default; configurable via `crawl.recurseIntoOtherTopics`)
- **`IrrelevantPage`** — non-mathematical pages (halts recursion and is persisted in `irrelevancies` so it is never retrieved again)

## Structure (`WikiMaths.slnx`)

- **`WikiMaths/`** — Domain models (`Models/`), hexagonal ports (`Ports/Primary/`, `Ports/Secondary/`), responsible roles (`Roles/`), and secondary adapters under `ExternalRequiredAdapters/`:
  - `ExternalRequiredAdapters/Classification/` — Pluggable `IPageClassifier` adapters:
    - `OnnxGliClassPageClassifierAdapter` + `HuggingFaceBpeTokenizer` (`Microsoft.ML.OnnxRuntime` in-process zero-shot classification with HuggingFace GLiClass ONNX models such as `knowledgator/gliclass-modern-base-v2.0-init`)
    - `LocalLlmHttpPageClassifierAdapter` (pure managed AOT HTTP client for local OpenAI-compatible servers: Ollama, `llama.cpp` `llama-server`, LM Studio, vLLM — supports any <= 16GB local model)
    - `HeuristicPageClassifierAdapter` & `FallbackPageClassifierAdapter` (deterministic zero-dependency classifier and resilience fallback)
  - `ExternalRequiredAdapters/Wikipedia/` — MediaWiki Action API client (AOT-safe source-generated JSON, login/BotPassword auth, registered low-use rate limiter, HTTP 429 `Retry-After` handling).
  - `ExternalRequiredAdapters/Sqlite/` — Direct `Microsoft.Data.Sqlite` persistence replicating writes to two separate SQLite databases (defaults: `{Pwd}/data/wikimaths.db` and `{Pwd}/data2/wikimaths.db`).
  - `ExternalRequiredAdapters/Logging/` — Serilog rolling flat file setup defaulting to `Warning` while recording lifecycle start/restart/stop events and full structured context on warnings and errors.
- **`WikiMaths.Cli/`** — Primary CLI adapter: zero-reflection argument parsing, strict config validation rejecting plaintext passwords, masked password input, max-5-line modern ANSI console display (or `--stdout`), and `Ctrl-C` bookmark persistence leaving the final console output visible with a blank line underneath.
- **`WikiMaths.Tests/`** — Primary test adapter with matching test adapters (`TestAdapters/`), 17 real scraped Wikipedia page fixtures (`Fixtures/`), unit tests, and budgeted live integration tests (`<= 20` Wikipedia API calls total).

## Logging Sink Audit (`Serilog.Sinks.SQLite`)

Audited `Serilog.Sinks.SQLite` v7.0.0 ([commit `c426948`](https://github.com/saleem-mirza/serilog-sinks-sqlite/commit/c42694873f9328915b04b6b0f7bb9bd3800faaae)): source review found no trojans or phone-homes, but rolling flat file (`Serilog.Sinks.File` 8.0.0) is used instead because the published NuGet binary lacks reproducible-build provenance and `LogEventExtensions.Json` uses reflection-based `JsonSerializer.Serialize`, which fails under .NET 10 NativeAOT.

## Usage

```bash
dotnet build WikiMaths.slnx
dotnet test WikiMaths.slnx

# Run with default Heuristic classifier
dotnet run --project WikiMaths.Cli -- --max-terms 25

# Run with local Ollama / llama-server LLM (<= 16GB)
dotnet run --project WikiMaths.Cli -- --classifier LocalLlm --llm-endpoint http://localhost:11434/v1/chat/completions --llm-model qwen2.5:7b

# Run with in-process ONNX GLiClass zero-shot classifier
dotnet run --project WikiMaths.Cli -- --classifier OnnxGliClass --onnx-model models/gliclass-modern-base-v2.0-init/model-int8-quantized.onnx

# NativeAOT publish (requires a platform C/C++ linker)
dotnet publish WikiMaths.Cli -c Release
```
