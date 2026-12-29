# WikiMaths Prompt 3 — British English (`Maths`), Informal vs. Formal Definitions, and Axiomatised Structures

## 1. Motivation

Inspecting the populated SQLite dictionary revealed two structural gaps in the `Term` model and a naming inconsistency:

1. **British English consistency:** Use `Maths` (not `Math`) across all domain types, file names, methods, SQLite tables, CLI output, and documentation (preserving BCL `System.Math` and verbatim Wikipedia titles/URLs).
2. **Informal vs. formal definitions:**
   - Umbrella and primitive notions (e.g. *Number*, *Quantity*, *Shape*, *Space (mathematics)*, *Number line*, *Axiom*, *Theorem*) have **no universal formal definition** and no axiom list — only an informal explanation. Roughly a few dozen to ~150 such concepts exist across Wikipedia mathematics.
   - Conversely, formally defined objects (*Prime number*, *Rational number*, *Scheme (mathematics)*, *Graph of a function*) and axiomatised structures (*Natural number*, *Real number*, *Group (mathematics)*, *Vector space*) benefit from storing **both** an accessible **informal definition** (typically from Wikipedia's lead or an informal/overview section) **and** their **formal definition** and/or **axioms**.
3. **Axiomatised structures (`MathsStructure`):**
   - In modern mathematics (Bourbaki / model theory), nearly every mathematical entity characterized by axioms instead of an explicit construction is a **structure** (carrier set/primitives + operations/relations + axioms) or an **axiom system** defining a class of structures (e.g. *Group*, *Ring*, *Field*, *Vector space*, *Metric space*, *Topological space*, *Natural number* via Peano axioms, *Real number* via complete ordered field axioms, *Set* / *ZFC*, *Euclid's axioms* / *Euclidean space*, *Peano axioms*).

## 2. Revised Domain Taxonomy

Rename all domain identifiers from `Math*` to `Maths*` and refine `MathsTerm` subclasses into **7 term kinds** (12 total `PageKind` classes):

### `MathsTerm` subclasses
1. **`InformalMathsObject`** (`TermKind.InformalObject`)
   - Umbrella or primitive mathematical nouns without a single formal definition or standalone axiom set (e.g. *Number*, *Quantity*, *Shape*, *Number line*, *Point (geometry)*, *Axiom*, *Mathematical proof*).
   - Expected content: `InformalDefinition` (+ Markdown); `FormalDefinition` is optional/empty; `Axioms` empty.
2. **`DefinedMathsObject`** (`TermKind.DefinedObject`)
   - Mathematical nouns defined formally/constructively in terms of simpler concepts (e.g. *Prime number*, *Rational number*, *Integer*, *Diophantine equation*, *Graph of a function*, *Line segment*, *Circle*, *Scheme (mathematics)*).
   - Expected content: `FormalDefinition` (+ Markdown), plus `InformalDefinition` (+ Markdown) when available.
3. **`AxiomatisedStructure`** (`TermKind.AxiomatisedStructure`)
   - Axiomatised mathematical structures, defined number systems, and axiom systems characterized by axioms (e.g. *Set (mathematics)*, *Natural number*, *Integer*, *Rational number*, *Real number*, *Complex number*, *Group (mathematics)*, *Ring (mathematics)*, *Field (mathematics)*, *Vector space*, *Metric space*, *Euclidean space*, *Peano axioms*, *Zermelo–Fraenkel set theory*, *Euclid's axioms*).
   - Expected content: `Axioms` (+ Markdown when containing terms), plus `InformalDefinition` and optional `FormalDefinition` / `Operations`.
4. **`MathsOperation`** (`TermKind.Operation`)
   - Operations, functions, operators, transforms, maps, and algorithms (e.g. *Binary operation*, *Addition*, *Fourier transform*).
5. **`MathsProperty`** (`TermKind.Property`)
   - Mathematical adjectives / unary predicates (e.g. *Associative property*, *Continuous*, *Compact*, *Open*, *Abelian*).
6. **`MathsRelationship`** (`TermKind.Relationship`)
   - Relations / predicates mapping objects to truth values (e.g. *Equivalence relation*, *Partial order*, *Equality*, *Isomorphism*, *Implicit function*).
7. **`MathsTheorem`** (`TermKind.Theorem`)
   - Specific named theorems, lemmas, corollaries, conjectures, laws, identities, inequalities, and named proofs (e.g. *Fermat's Last Theorem*, *Goldbach's conjecture*, *Wiles's proof of Fermat's Last Theorem*). General meta-concepts (*Theorem*, *Axiom*, *Mathematical proof*) are classified as `InformalMathsObject` / `DefinedMathsObject`, not `MathsTheorem`.

### Non-term domain classes (renamed to `Maths*`)
8. **`MathsArea`** (`PageKind.Area`)
9. **`MathsPerson`** (`PageKind.Person`) — records links to related domain entities in `person_relations`.
10. **`MathsPublication`** (`PageKind.Publication`)
11. **`OtherMathsTopic`** (`PageKind.OtherTopic`) — halts recursion by default (`crawl.recurseIntoOtherTopics`).
12. **`IrrelevantPage`** (`PageKind.Irrelevancy`) — halts recursion and persists to `irrelevancies` so it is never retrieved again.

## 3. Dual Definitions (`InformalDefinition` & `FormalDefinition`)

Every `MathsTerm` stores:
- `InformalDefinition` & `MarkdownInformalDefinition` — intuitive/informal explanation (from Wikipedia's lead paragraph or an informal/overview section; empty only if none exists).
- `FormalDefinition` & `MarkdownFormalDefinition` — rigorous formal definition (from `Definition` / `Formal definition` / `Classic definition` section, or a formally stated lead definition; empty for purely informal terms like *Number*).
- `DefinitionForm` enum (`InformalOnly`, `Formal`, `Axiomatised`, `FormalAndAxiomatised`) — explicitly indicates whether the term is informally described only, formally defined, defined by axioms, or both.
- Existing fields preserved: `Axioms`, `MarkdownAxioms`, `Operations`, `MarkdownOperations`, `GlossOrLeadSection`, `IsGlossFallbackToLead`, `TableOfContentsMarkdown`, `ReferencedTermTitles`, `Areas`, `ClassificationConfidence`, `ClassificationSource`, `ScrapedAtUtc`.

Validation/warning rules in `DictionaryBuilderRole`:
- Do **not** warn about missing formal definition on `InformalMathsObject` if `InformalDefinition` is present.
- Log a contextual `Warning` if a `DefinedMathsObject` has no `FormalDefinition`, or if a `MathsStructure` has no `Axioms` (and no `FormalDefinition`).

## 4. Classifier Updates

Update `PageFeatureBuilder.TaxonomyLabels` (shared by `OnnxGliClassPageClassifierAdapter`, `LocalLlmHttpPageClassifierAdapter`, and `HeuristicPageClassifierAdapter`) to the 12-class taxonomy:
- Distinguish `InformalMathsObject` vs `DefinedMathsObject` vs `MathsStructure` (using axiom presence, formal definition cues, axiom-system titles/categories, and zero-shot/LLM labels).
- Accept both `Maths*` and `Math*` label spellings in `PageFeatureBuilder.TryParsePageKind` for robustness with external LLMs.

## 5. SQLite Schema & Database Rebuild

Rename tables to British English (`maths_areas`, `maths_terms`, `maths_people`, `person_relations`, `maths_publications`, `other_topics`, `irrelevancies`, `crawl_bookmark`) and store `informal_definition`, `markdown_informal_definition`, `formal_definition`, `markdown_formal_definition`, and `definition_form` on `maths_terms`.

Empty `data/wikimaths.db` and `data2/wikimaths.db`, rebuild from `Mathematics#Areas_of_mathematics`, verify all unit and budgeted live integration tests pass with zero warnings, and commit.
