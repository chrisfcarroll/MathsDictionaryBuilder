# WikiMaths

A .NET 10 (NativeAOT-compatible) hexagonal application that incrementally builds a locally stored SQLite dictionary of mathematical areas, terms, people, publications, and related topics from Wikipedia.

## Domain Taxonomy

- **`MathsTerm`** (abstract; stores both `InformalDefinition` and `FormalDefinition` in plain text and hyperlinked Markdown, plus `DefinitionForm`: `InformalOnly`, `Formal`, `Axiomatised`, `FormalAndAxiomatised`) subclassed into:
  - `InformalMathsObject` — umbrella or primitive concepts with informal definitions only (e.g. *Number*, *Quantity*, *Shape*, *Number line*, *Axiom*, *Theorem*, *Mathematical proof*)
  - `DefinedMathsObject` — formally constructed objects (e.g. *Prime number*, *Integer*, *Rational number*, *Diophantine equation*, *Graph of a function*, *Scheme*)
  - `AxiomatisedStructure` — axiomatised structures, number systems, and axiom systems (e.g. *Set*, *Natural number*, *Integer*, *Rational number*, *Real number*, *Group*, *Ring*, *Field*, *Vector space*, *Metric space*, *Euclidean space*, *Peano axioms*, *ZFC*, *Euclid's axioms*)
  - `MathsOperation` — operations, functions, operators, transforms, algorithms (*Binary operation*, *Addition*, *Fourier transform*)
  - `MathsProperty` — mathematical adjectives / unary predicates (*Associative property*, *Continuous*, *Compact*, *Open*)
  - `MathsRelationship` — relations mapping objects to truth values (*Equivalence relation*, *Partial order*, *Equality*, *Isomorphism*, *Implicit function*)
  - `MathsTheorem` — named theorems, lemmas, conjectures, identities, inequalities, and named proofs (*Fermat's Last Theorem*, *Goldbach's conjecture*, *Wiles's proof of Fermat's Last Theorem*)
- **`MathsArea`** — branches and subfields of mathematics (*Number theory*, *Algebraic geometry*, *Category theory*)
- **`MathsPerson`** — mathematicians, recording links to related domain entities (`maths_people` + `person_relations`)
- **`MathsPublication`** — mathematical books, treatises, and journals (*Euclid's Elements*)
- **`OtherMathsTopic`** — historical, philosophical, or general maths topics (halts recursion by default; configurable via `crawl.recurseIntoOtherTopics`)
- **`IrrelevantPage`** — non-mathematical pages (halts recursion and persists to `irrelevancies` so it is never retrieved again)

## Classifier Sizing & WebAssembly Notes

| Provider | Model | Disk Size | Runtime RAM | Browser WASM |
|---|---|---|---|---|
| `Heuristic` (default) | Built-in deterministic rules | 0 MB | ~30–50 MB | Runs directly in Blazor WASM |
| `OnnxGliClass` | `knowledgator/gliclass-modern-base-v2.0-init` (INT4 / INT8) | 97 MB / 153 MB | ~250–550 MB | Fits WASM memory via `onnxruntime-web` (JS interop from Blazor WASM) |
| `LocalLlm` | e.g. `qwen2.5:7b` (Q4_K_M) via Ollama / `llama-server` | ~4.7 GB | ~5.5–7 GB | Too large for CPU WASM; call over HTTP or use 1.5B–3B INT4 on WebGPU |

## Structure (`WikiMaths.slnx`)

- **`WikiMaths/`** — Domain models (`Models/`), ports (`Ports/Primary/`, `Ports/Secondary/`), responsible roles (`Roles/`, including `MathMlRenderer` emitting LaTeX in Markdown and readable ASCII/Unicode in plain text), and secondary adapters under `ExternalRequiredAdapters/` (`Classification/`, `Extraction/`, `Wikipedia/`, `Sqlite/`, `Logging/`).
- **`WikiMaths.Cli/`** — Primary CLI adapter: zero-reflection argument parsing, strict config validation rejecting plaintext passwords, masked password input, max-5-line modern ANSI console display (or `--stdout`), and `Ctrl-C` bookmark persistence leaving the final console output visible with a blank line underneath.
- **`WikiMaths.Tests/`** — Primary test adapter with matching test adapters (`TestAdapters/`), 23 real scraped Wikipedia page fixtures (`Fixtures/`), unit tests, and budgeted live integration tests (`<= 20` Wikipedia API calls total).

## Usage

```bash
dotnet build WikiMaths.slnx
dotnet test WikiMaths.slnx

dotnet run --project WikiMaths.Cli -- --max-terms 50
dotnet run --project WikiMaths.Cli -- --classifier LocalLlm --extractor LocalLlm --llm-endpoint http://localhost:11434/v1/chat/completions --llm-model qwen2.5:7b
dotnet run --project WikiMaths.Cli -- --classifier OnnxGliClass --onnx-model models/gliclass-modern-base-v2.0-init/model-int8-quantized.onnx
```
