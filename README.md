# WikiMaths

A .NET 10 (NativeAOT-compatible) hexagonal application that incrementally builds a locally stored SQLite dictionary of mathematical areas, terms, definitions, axioms, operations, glosses, and tables of contents from Wikipedia.

## Structure (`WikiMaths.slnx`)

- **`WikiMaths/`** — Domain model (`Models/`), hexagonal ports (`Ports/Primary/`, `Ports/Secondary/`), responsible roles (`Roles/`), and secondary adapters under `ExternalRequiredAdapters/`:
  - `ExternalRequiredAdapters/Wikipedia/` — MediaWiki Action API client (AOT-safe source-generated JSON, login/BotPassword auth, registered low-use rate limiter, HTTP 429 `Retry-After` handling).
  - `ExternalRequiredAdapters/Sqlite/` — Direct `Microsoft.Data.Sqlite` persistence replicating writes to two separate SQLite databases (defaults: `{Pwd}/data/wikimaths.db` and `{Pwd}/data2/wikimaths.db`).
  - `ExternalRequiredAdapters/Logging/` — Serilog rolling flat file setup defaulting to `Warning` while recording lifecycle start/restart/stop events and full structured context on warnings and errors.
- **`WikiMaths.Cli/`** — Primary CLI adapter: zero-reflection argument parsing, strict config validation rejecting plaintext passwords, masked password input, max-5-line modern ANSI console display (or `--stdout`), and `Ctrl-C` bookmark persistence leaving the final console output visible with a blank line underneath.
- **`WikiMaths.Tests/`** — Primary test adapter with matching test adapters (`TestAdapters/`), 10 real scraped Wikipedia page fixtures (`Fixtures/`), unit tests, and budgeted live integration tests (`<= 20` Wikipedia API calls total).

## Logging Sink Audit (`Serilog.Sinks.SQLite`)

Audited `Serilog.Sinks.SQLite` v7.0.0 ([commit `c426948`](https://github.com/saleem-mirza/serilog-sinks-sqlite/commit/c42694873f9328915b04b6b0f7bb9bd3800faaae)): source review found no trojans or phone-homes, but rolling flat file (`Serilog.Sinks.File` 8.0.0) is used instead because the published NuGet binary lacks reproducible-build provenance and `LogEventExtensions.Json` uses reflection-based `JsonSerializer.Serialize`, which fails under .NET 10 NativeAOT.

## Usage

```bash
dotnet build WikiMaths.slnx
dotnet test WikiMaths.slnx

dotnet run --project WikiMaths.Cli -- --max-terms 25
dotnet run --project WikiMaths.Cli -- --username MyWikiUser --password-stdin

# NativeAOT publish (requires a platform C/C++ linker)
dotnet publish WikiMaths.Cli -c Release
```
