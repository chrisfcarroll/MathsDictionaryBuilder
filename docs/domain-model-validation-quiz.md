# Domain-Model Validation Quiz & Evaluation (306-Term Crawl)

**Crawl snapshot:** `data/wikimaths.db` (`306` terms, `533` definitions, `91` areas, `32` people, `5` publications, `21` other topics, `58` irrelevancies; 100% dual-DB parity; 100% Wikidata QID coverage across all 4 entity tables; 0 Area↔Term overlaps; 0 raw HTML/`\displaystyle` leaks).  
**Model under test:** [`PageKind`](../WikiMaths/Models/PageClassification.cs), [`TermKind`](../WikiMaths/Models/PageClassification.cs), [`DefinitionForm`](../WikiMaths/Models/PageClassification.cs), [`DefinitionKind`](../WikiMaths/Models/MathsDefinition.cs), and the [`MathsTerm`](../WikiMaths/Models/MathsTerm.cs) hierarchy at commit `38575fb`.

---

## Methodology

A domain model is only "right" when every ontological statement implied by storing an entry in a given class/enum is mathematically true — and when two mathematically equivalent kinds of entity are not forced into incompatible buckets.

To test this without circularity:

1. **Part 1 (Blind Quiz)** states **40 multiple-choice sentences** drawn directly from real entries in our 306-term crawl, written purely in mathematical language with **no C# enum names or database labels visible**. A mathematician (or domain expert) can answer Part 1 completely blind.
2. **Part 2 (Evaluation vs Current Model)** compares the domain-expert answer to what our **current C# domain model and 306-term SQLite database actually imply**.
3. Each discrepancy is classified strictly into one of four verdicts:
   - **`MATCH`** — The domain model represents the mathematical distinction faithfully, and the 306-term crawl classified/extracted it accurately.
   - **`TYPE A` (Domain-Model Gap)** — Even with a *perfect* classifier, our current C# ontology cannot express the mathematical truth cleanly (e.g., it conflates distinct mathematical kinds, couples extraction status to ontological kind, or lacks a needed category/axis).
   - **`TYPE B` (Classifier / Extractor Bug)** — Our current domain model *can* represent the term adequately, but heuristics/Wikidata misrouted it or extracted the wrong definition/axioms.
   - **`TYPE A + B`** — Both an ontological gap in the model and a classifier/extractor error are exposed simultaneously.

---

## Part 1 — Blind Domain-Expert Multiple-Choice Quiz

*Answer each question purely from real mathematics, without consulting the database or C# types.*

### Suite 1 — Objects, Unique Constants, Substructures & Axiomatised Structures

**Q1.** *Prime ideal* is the name of …  
(a) an axiomatised structure  
(b) a unique mathematical object  
(c) both of the above  
(d) none of the above (it is a qualified substructure / subset defined relative to an ambient ring)

**Q2.** *Integer* ($\mathbb{Z}$) is best described as …  
(a) a class of axiomatised structures with many non-isomorphic models (like groups or topological spaces)  
(b) a canonical mathematical object / number system, unique up to canonical isomorphism (and its elements)  
(c) an informal concept with no formal definition  
(d) an axiom system

**Q3.** *Group (mathematics)* is the name of …  
(a) a class of axiomatised algebraic structures with many non-isomorphic models  
(b) a unique mathematical object  
(c) a mathematical operation  
(d) a mathematical theorem

**Q4.** *Pi* ($\pi$) is the name of …  
(a) an axiomatised structure  
(b) a general class of mathematical objects (like *prime number* or *manifold*)  
(c) a unique mathematical constant / specific real number  
(d) an informal object with no formal definition

**Q5.** *Empty set* ($\emptyset$) is the name of …  
(a) an informal umbrella concept lacking a formal definition  
(b) a unique canonical mathematical object (unique by the axiom of extensionality)  
(c) a class of axiomatised structures  
(d) a binary relation

**Q6.** Ontologically, *Commutative ring* and *Noetherian ring* …  
(a) belong to the exact same category: both are subclasses of the axiomatised structure *ring* defined by adding extra conditions  
(b) belong to fundamentally different ontological categories (one is an axiomatised structure; the other is not)  
(c) are both unique canonical objects  
(d) are both mathematical properties (adjectives), not structures

**Q7.** *Basis (linear algebra)* is the name of …  
(a) an axiomatised structure in its own right  
(b) a unique object  
(c) a qualified subset / indexed family of vectors defined within an ambient vector space  
(d) a mathematical operation

**Q8.** *Peano axioms* is the name of …  
(a) a mathematical structure (like a group or a ring)  
(b) a formal axiom system (a set of axioms characterising the natural numbers)  
(c) a theorem  
(d) a unique number

**Q9.** *Parallel postulate*, *Axiom of choice*, and *Axiom of infinity* …  
(a) all belong to the same ontological category: each is an individual mathematical axiom / postulate  
(b) belong to three different ontological categories (a structure, a theorem, and an informal object)  
(c) are all proved theorems  
(d) are all classes of algebraic structures

**Q10.** *Composite number* and *Elliptic curve* are …  
(a) genuinely informal mathematical concepts (like *number* or *shape*) that have no standard formal definition  
(b) formally defined mathematical object classes (even if a particular Wikipedia introduction states them in prose)  
(c) axiomatised structures  
(d) meta-mathematical topics

---

### Suite 2 — Propositions, Conjectures, Paradoxes & Proofs

**Q11.** *Fermat's Last Theorem* is the name of …  
(a) a proved mathematical theorem (proposition)  
(b) an unsolved conjecture  
(c) a proof technique  
(d) an axiom

**Q12.** *Goldbach's conjecture* and *P versus NP problem* are …  
(a) proved theorems  
(b) open conjectures / unsolved mathematical problems (propositions whose truth value is currently unknown)  
(c) axioms  
(d) mathematical objects

**Q13.** *Russell's paradox* is …  
(a) a proved theorem of naive set theory  
(b) a paradox / antinomy (an inconsistency / contradiction derived from naive comprehension, showing a system is inconsistent)  
(c) an axiomatised structure  
(d) an operation

**Q14.** *Wiles's proof of Fermat's Last Theorem* is …  
(a) a theorem (a mathematical proposition)  
(b) a specific mathematical proof of a theorem  
(c) an axiomatised structure  
(d) an area of mathematics

**Q15.** *Cantor's diagonal argument* and *Mathematical induction* are …  
(a) a theorem and an informal object, respectively  
(b) both proof techniques / methods of proof  
(c) both axiomatised structures  
(d) both algebraic operations

**Q16.** *Axiom of choice* is …  
(a) a proved theorem of ZF set theory  
(b) an independent set-theoretic axiom (not a theorem of ZF)  
(c) a mathematical operation  
(d) a binary relation

---

### Suite 3 — Operations, Functions, Morphisms, Relations & Properties

**Q17.** *Addition* and *Dot product* are …  
(a) mathematical operations  
(b) axiomatised structures  
(c) mathematical theorems  
(d) mathematical properties

**Q18.** *Inner product space* is the name of …  
(a) a mathematical operation  
(b) a class of axiomatised structures (a vector space equipped with an inner product satisfying inner-product axioms)  
(c) a unique mathematical object  
(d) a binary relation

**Q19.** *Homeomorphism* is the name of …  
(a) an axiomatised structure  
(b) a structure-preserving invertible map / morphism (specifically an isomorphism in the category of topological spaces)  
(c) a theorem  
(d) an arithmetic operation

**Q20.** Ontologically, *Morphism*, *Isomorphism*, *Homeomorphism*, *Functor*, and *Natural transformation* …  
(a) belong to four unrelated categories (object, relation, axiomatised structure, theorem)  
(b) all belong to the family of maps / structure-preserving morphisms (and higher morphisms) between structures  
(c) are all binary truth-valued relations  
(d) are all proved theorems

**Q21.** *Function (mathematics)* is …  
(a) an axiomatised structure with structure axioms  
(b) a fundamental mathematical map/mapping concept (formally defined as a special binary relation or primitive mapping)  
(c) a theorem  
(d) a unary property

**Q22.** *Measure (mathematics)* is …  
(a) a unary mathematical property / adjective (like *associative* or *compact*)  
(b) a set function $\mu: \Sigma \to [0, \infty]$ assigning non-negative extended real values to measurable sets (satisfying countable additivity)  
(c) a binary relation  
(d) a theorem

**Q23.** *Perpendicular* and *Parallel (geometry)* are …  
(a) informal mathematical objects  
(b) binary geometric relations between lines, vectors, or subspaces (symmetric, truth-valued relations)  
(c) axiomatised structures  
(d) operations

**Q24.** *Logical consequence* ($\models$ / $\vdash$) is …  
(a) a mathematical operation  
(b) a relation between sets of premises/formulae and a conclusion  
(c) an axiomatised structure  
(d) a unique constant

---

### Suite 4 — Meta-Mathematical Concepts, Research Programmes & Domain Boundaries

**Q25.** *Axiomatic system* and *Formal system* are …  
(a) an axiomatised structure and an informal object, respectively  
(b) meta-mathematical / logical concepts (general notions about how mathematical theories are formulated, not particular structures like groups)  
(c) proved theorems  
(d) areas of mathematics

**Q26.** *Theorem*, *Axiom*, and *Conjecture* (the general concepts, not any specific named theorem or axiom) are …  
(a) informal mathematical objects (like *shape* or *number*)  
(b) meta-mathematical / proof-theoretic concepts describing kinds of statements in mathematics  
(c) axiomatised structures  
(d) operations

**Q27.** *Erlangen program* is …  
(a) a mathematical object  
(b) a historical mathematical research programme / methodological perspective (an "other mathematical topic", not a mathematical term/object)  
(c) a theorem  
(d) an area of mathematics

**Q28.** *Hecke algebra* is …  
(a) a major branch/area of mathematics (like *Number theory* or *Topology*)  
(b) a mathematical object / class of algebras (a mathematical term)  
(c) a publication  
(d) irrelevant to mathematics

**Q29.** *Abel Prize*, *Ray (optics)*, and *Universe* (physical cosmos) are …  
(a) genuine mathematical terms (objects)  
(b) outside the core mathematical term dictionary (an award / non-maths physics & cosmology pages — `OtherTopic` or `Irrelevancy`)  
(c) axiomatised structures  
(d) areas of mathematics

**Q30.** *Area*, *Distance*, *Radius*, *One-dimensional space*, and *AKS primality test* are …  
(a) irrelevant non-mathematical pages that should be excluded from a maths dictionary  
(b) genuine core mathematical terms (geometric quantities/objects and a landmark primality-testing algorithm)  
(c) biographies of mathematicians  
(d) publications

---

### Suite 5 — Axioms vs Defining Conditions & `DefinitionKind` Semantics

**Q31.** The two conditions defining a *Prime ideal* $P \subsetneq R$ ($P \neq R$, and $ab \in P \implies a \in P \lor b \in P$) are …  
(a) structure axioms of an axiomatised structure (`ByAxiomatisation`)  
(b) defining conditions / predicates selecting a qualified subset of a ring (`ByProperty`)  
(c) a recursive definition (`ByRecursion`)  
(d) an informal gloss (`Informal`)

**Q32.** In standard mathematics, *Real number* ($\mathbb{R}$) is defined …  
(a) only informally  
(b) only by construction (Dedekind cuts / Cauchy sequences)  
(c) only by axiomatisation (complete ordered field)  
(d) by **both** axiomatisation (complete ordered field axioms, unique up to unique isomorphism) **and** explicit constructions from $\mathbb{Q}$ (Dedekind cuts, Cauchy sequences)

**Q33.** In standard mathematics, *Topological space* is defined …  
(a) only informally  
(b) via a primary axiomatisation (e.g. open sets) plus several equivalent characterisations (neighbourhoods, closed sets, Kuratowski closure operator)  
(c) as a unique canonical object  
(d) solely by recursion

**Q34.** *Cauchy sequence* is defined …  
(a) by construction (`ByConstruction`)  
(b) by a formal predicate/property on a sequence (`ByProperty`: $\forall \varepsilon > 0\,\exists N\,\forall m,n \ge N,\, d(x_m, x_n) < \varepsilon$)  
(c) by axiomatisation (`ByAxiomatisation`)  
(d) by universal property (`ByUniversalProperty`)

**Q35.** In standard mathematics, *Natural number* ($\mathbb{N}$) can be characterised …  
(a) only informally  
(b) both axiomatically (Peano axioms) and constructively (e.g. von Neumann ordinals in ZFC)  
(c) solely as an operation  
(d) solely as a relation

**Q36.** *Hilbert's Nullstellensatz* has …  
(a) only an informal gloss  
(b) a precise formal mathematical statement (`FormalStatement`: over an algebraically closed field $k$, $I(V(J)) = \sqrt{J}$)  
(c) structure axioms (`ByAxiomatisation`)  
(d) a recursive definition

---

### Suite 6 — Consistency & Ontological Invariant Stress-Tests

**Q37.** Should the six specific numbers *$0$*, *$-1$*, *One half* ($\tfrac{1}{2}$), *Square root of 2* ($\sqrt{2}$), *Pi* ($\pi$), and *E* ($e$) all share the same ontological kind?  
(a) Yes — all six are specific mathematical constants / particular numbers (unique mathematical values)  
(b) No — $0$ is an informal object while $-1, \tfrac{1}{2}, \sqrt{2}, \pi, e$ are formally defined objects  
(c) No — they should be split across structures and theorems  
(d) No — none of them is a mathematical term

**Q38.** Consider *One-dimensional space*, *Two-dimensional space*, *Three-dimensional space*, and *Real coordinate space* ($\mathbb{R}^n$). Ontologically they …  
(a) rightly belong to four different categories (irrelevant, axiomatised structure, informal object, defined object)  
(b) belong to the same ontological family (canonical geometric spaces / Euclidean coordinate spaces of specified dimension)  
(c) are all binary relations  
(d) are all theorems

**Q39.** Consider *Finite group*, *Lie group*, *Finite field*, *Algebraically closed field*, and *Complete metric space*. Ontologically they …  
(a) should be split across `AxiomatisedStructure` (*Finite field*, *Complete metric space*) and `DefinedObject` (*Finite group*, *Lie group*, *Algebraically closed field*)  
(b) all share the same ontological nature: each is a **qualified / specialised subclass of an axiomatised structure** (a base structure satisfying additional axioms or properties)  
(c) are all unique canonical objects  
(d) are all mathematical operations

**Q40.** *Identity element* is the name of …  
(a) a mathematical theorem  
(b) a distinguished element defined relative to a set equipped with a binary operation ($e * s = s = s * e$)  
(c) an axiomatised structure  
(d) an area of mathematics

---

## Part 2 — Domain-Expert Evaluation vs Current Domain Model & 306-Term DB

Every database column below was queried verbatim from `data/wikimaths.db` after the 306-term crawl.

### Suite 1 — Objects, Unique Constants, Substructures & Axiomatised Structures

| # | Term(s) | Expert Answer | Mathematical Justification | Current C# Model & 306-Term DB Implication | Verdict |
|---|---|---|---|---|---|
| **Q1** | *Prime ideal* (`Q863912`) | **(d)** | A prime ideal is a qualified subset/substructure inside an ambient ring, not a standalone axiomatised structure or unique object. | `TermKind.DefinedObject`, `FormalAndAxiomatised`, `ax=2`, defs: `[Informal, ByAxiomatisation, ByEquivalence]`. Class is right (`DefinedObject`), **but** DB implies it is axiomatised with 2 axioms (see Q31) and model cannot distinguish a substructure from a standalone object or constant. | **TYPE A** *(partial match on `TermKind`, gap on substructure & axioms vs defining conditions)* |
| **Q2** | *Integer* (`Q12503`) | **(b)** | $\mathbb{Z}$ is a canonical number system (unique up to canonical isomorphism), not a class of many non-isomorphic structures like `Group`. | `TermKind.AxiomatisedStructure`, `Formal`, `ax=0`, defs: `[ByProperty, ByConstruction]`. Current model explicitly lumps canonical number systems into `AxiomatisedStructure` (see `MathsTerm.cs` doc comment). | **TYPE A** |
| **Q3** | *Group (mathematics)* (`Q83478`) | **(a)** | Textbook axiomatised algebraic structure class with many non-isomorphic models. | `TermKind.AxiomatisedStructure`, `FormalAndAxiomatised`, `ax=3`, `op=1`, defs: `[Informal, ByAxiomatisation]`. | **MATCH** |
| **Q4** | *Pi* (`Q167`) | **(c)** | $\pi$ is a specific, unique real constant, not a general class/kind like `Prime number` or `Manifold`. | `TermKind.DefinedObject`, `Formal`, `ax=0`, defs: `[Informal, Other, ByConstruction, ByConstruction]`. Model has no `MathsConstant` / `UniqueObject` distinction; conflates unique constants with general classes. | **TYPE A** |
| **Q5** | *Empty set* (`Q226183`) | **(b)** | $\emptyset$ is a unique canonical object formally defined in set theory (unique by extensionality). | `TermKind.InformalObject`, `InformalOnly`, `ax=0`, defs: `[Informal, ByAxiomatisation]`. Both conflates extraction status with ontology (`InformalObject`) AND lacks `CanonicalObject`. | **TYPE A + B** |
| **Q6** | *Commutative ring* (`Q858656`) vs *Noetherian ring* (`Q582271`) | **(a)** | Both are rings with one additional axiom/condition (commutativity vs ascending chain condition on ideals). | *Commutative ring* → `AxiomatisedStructure` (`Formal`, `ax=0`); *Noetherian ring* → `DefinedObject` (`Formal`, `ax=0`). Our binary `AxiomatisedStructure` vs `DefinedObject` split has no principled boundary for qualified structures. | **TYPE A** |
| **Q7** | *Basis (linear algebra)* (`Q189569`) | **(c)** | A basis is a linearly independent spanning subset of a vector space, not a standalone axiomatised structure. | `TermKind.AxiomatisedStructure`, `FormalAndAxiomatised`, `ax=2`, defs: `[Informal, ByAxiomatisation]`. Two defining conditions triggered `AxiomatisedStructure` + `ByAxiomatisation`. | **TYPE A + B** |
| **Q8** | *Peano axioms* (`Q842755`) | **(b)** | A formal axiom system (syntax/postulates), not a semantic structure class like `Group`. | `TermKind.AxiomatisedStructure`, `Axiomatised`, `ax=10`, defs: `[Informal, ByAxiomatisation]`. Model explicitly conflates axiom systems (`Peano axioms`, `ZFC`) with structure classes (`Group`). | **TYPE A** |
| **Q9** | *Parallel postulate* (`Q207014`), *Axiom of choice* (`Q179692`), *Axiom of infinity* (`Q920450`) | **(a)** | All three are individual mathematical axioms/postulates. | Scattered across **3 different `TermKind`s**: *Parallel postulate* → `AxiomatisedStructure`; *Axiom of choice* → `Theorem`; *Axiom of infinity* → `InformalObject`. Model has no `Axiom` / `AxiomSystem` kind at all. | **TYPE A + B** |
| **Q10** | *Composite number* (`Q50707`) & *Elliptic curve* (`Q268493`) | **(b)** | Both have completely standard formal mathematical definitions; neither is an intrinsically informal umbrella concept like *Number* or *Shape*. | Both stored as `TermKind.InformalObject` (`InformalOnly`) solely because their Wikipedia prose didn't trigger our formal-definition regex! Exposes the fundamental flaw of making `InformalObject` vs `DefinedObject` an ontological `TermKind` split. | **TYPE A + B** |

### Suite 2 — Propositions, Conjectures, Paradoxes & Proofs

| # | Term(s) | Expert Answer | Mathematical Justification | Current C# Model & 306-Term DB Implication | Verdict |
|---|---|---|---|---|---|
| **Q11** | *Fermat's Last Theorem* (`Q132469`) | **(a)** | Landmark proved theorem in number theory. | `TermKind.Theorem`, `Formal`, defs: `[FormalStatement(Lead)]`. | **MATCH** |
| **Q12** | *Goldbach's conjecture* (`Q485520`) & *P versus NP problem* (`Q746242`) | **(b)** | Famous unsolved open problems/conjectures — NOT proved theorems. | Both stored as `TermKind.Theorem` (`Formal`, `FormalStatement`). Model has no `PropositionStatus` or `Conjecture` kind, forcing open conjectures to be labelled `Theorem`. | **TYPE A** |
| **Q13** | *Russell's paradox* (`Q33401`) | **(b)** | A paradox / inconsistency showing naive comprehension is contradictory — categorically distinct from a theorem. | `TermKind.Theorem`, `Formal`, defs: `[FormalStatement(Lead)]`. Model forces paradoxes into `Theorem`. | **TYPE A** |
| **Q14** | *Wiles's proof of Fermat's Last Theorem* (`Q8001607`) | **(b)** | A *proof* of a theorem, not the theorem (proposition) itself. | `TermKind.Theorem`, `Formal`, defs: `[FormalStatement(Lead)]`. Model conflates propositions with proofs (`MathsTheorem` doc comment explicitly dumps named proofs into `Theorem`). | **TYPE A** |
| **Q15** | *Cantor's diagonal argument* (`Q729471`) & *Mathematical induction* (`Q178377`) | **(b)** | Both are proof techniques / methods of reasoning. | Split across two wrong kinds: *Cantor's diagonal argument* → `Theorem` (`InformalOnly`); *Mathematical induction* → `InformalObject` (`InformalOnly`). Model lacks a `ProofOrMethod` category. | **TYPE A** |
| **Q16** | *Axiom of choice* (`Q179692`) | **(b)** | Independent axiom of set theory (proved independent of ZF by Gödel & Cohen), definitely not a theorem of ZF. | `TermKind.Theorem`, `Formal`, defs: `[FormalStatement, ByAxiomatisation, ByConstruction, ByAxiomatisation]`. Misclassified as `Theorem` and model lacks `Axiom`. | **TYPE A + B** |

### Suite 3 — Operations, Functions, Morphisms, Relations & Properties

| # | Term(s) | Expert Answer | Mathematical Justification | Current C# Model & 306-Term DB Implication | Verdict |
|---|---|---|---|---|---|
| **Q17** | *Addition* (`Q32043`) & *Dot product* (`Q181365`) | **(a)** | Both are binary mathematical operations. | Both `TermKind.Operation` (`Formal`). | **MATCH** |
| **Q18** | *Inner product space* (`Q214159`) | **(b)** | A vector space equipped with an inner product — a classic axiomatised structure class (with 3 axioms already extracted!). | `TermKind.Operation`, `FormalAndAxiomatised`, `ax=3`, `op=1`. Pure heuristic bug (title matched `"product"` before `"space"`!). | **TYPE B** |
| **Q19** | *Homeomorphism* (`Q202906`) | **(b)** | A bijective continuous map with continuous inverse — an isomorphism of topological spaces, NOT an axiomatised structure. | `TermKind.AxiomatisedStructure`, `FormalAndAxiomatised`, `ax=3`, defs: `[Informal, ByAxiomatisation]`. Both lacks a `Morphism`/`Map` kind AND misread its 3 defining properties as structure axioms. | **TYPE A + B** |
| **Q20** | *Morphism* (`Q1948412`), *Isomorphism* (`Q189112`), *Homeomorphism* (`Q202906`), *Functor* (`Q864475`), *Natural transformation* (`Q1442189`) | **(b)** | All five are structure-preserving maps / morphisms (0-, 1-, 2-morphisms in category theory). | Scattered across **4 completely different `TermKind`s**: *Morphism* & *Functor* → `DefinedObject`; *Isomorphism* → `Relationship`; *Homeomorphism* → `AxiomatisedStructure`; *Natural transformation* → `Theorem`! Exposes lack of `MathsMorphism`/`MathsMap` + classifier errors. | **TYPE A + B** |
| **Q21** | *Function (mathematics)* (`Q11348`) | **(b)** | A mapping concept; its 2 conditions (totality & univalence) are defining conditions of a functional relation, not axioms of an axiomatised structure. | `TermKind.DefinedObject`, `FormalAndAxiomatised`, `ax=2`, defs: `[Informal, ByAxiomatisation]`. `TermKind` is passable without a `Map` kind, but `FormalAndAxiomatised` / `ByAxiomatisation` mislabels defining conditions as axioms. | **TYPE A** |
| **Q22** | *Measure (mathematics)* (`Q192276`) | **(b)** | A countably additive set function $\mu: \Sigma \to [0, \infty]$, not a unary adjective/predicate like *associative*. | `TermKind.Property` (`Heuristic+Wikidata`), `FormalAndAxiomatised`, `ax=2`, defs: `[Informal, ByAxiomatisation]`. Wikidata/heuristic mapped it to `Property` and extracted its defining conditions as axioms. | **TYPE A + B** |
| **Q23** | *Perpendicular* (`Q205034`) & *Parallel (geometry)* (`Q53875`) | **(b)** | Both are standard symmetric binary geometric relations ($\perp$, $\parallel$). | Both stored as `TermKind.InformalObject` (`InformalOnly`). Our `MathsRelationship` class already exists and fits cleanly — pure classifier miss! | **TYPE B** |
| **Q24** | *Logical consequence* (`Q374182`) | **(b)** | A relation ($\models$ / $\vdash$) between premises and a conclusion, not an operation. | `TermKind.Operation` (`InformalOnly`). `MathsRelationship` already exists — pure classifier miss! | **TYPE B** |

### Suite 4 — Meta-Mathematical Concepts, Research Programmes & Domain Boundaries

| # | Term(s) | Expert Answer | Mathematical Justification | Current C# Model & 306-Term DB Implication | Verdict |
|---|---|---|---|---|---|
| **Q25** | *Axiomatic system* (`Q792542`) & *Formal system* (`Q649732`) | **(b)** | Both are meta-mathematical / proof-theoretic frameworks, not specific structures or informal objects. | Split across `AxiomatisedStructure` (*Axiomatic system*, with 9 spurious "axioms" scraped from timeline/discussion sections!) and `InformalObject` (*Formal system*). Model lacks a `MetaMathsConcept` home. | **TYPE A + B** |
| **Q26** | *Theorem* (`Q65943`), *Axiom* (`Q17736`), *Conjecture* (`Q319141`) | **(b)** | Meta-mathematical concepts describing kinds of logical statements, not mathematical objects like circles or integers. | All three stored as `TermKind.InformalObject` (`InformalOnly`). Model lacks `MetaMathsConcept` (or routing to `OtherTopic`). | **TYPE A** |
| **Q27** | *Erlangen program* (`Q315296`) | **(b)** | Felix Klein's 1872 historical research programme — an `OtherTopic`, not a mathematical object. | `TermKind.InformalObject` (`InformalOnly`). `OtherTopic` already exists — classifier bug. | **TYPE B** |
| **Q28** | *Hecke algebra* | **(b)** | A class of associative algebras (a mathematical structure/object), NOT a branch/area of mathematics. | Stored in `maths_areas` (`area_key = 'Hecke algebra'`)! Title ended in `"algebra"`, falsely triggering `Area` classification. | **TYPE B** |
| **Q29** | *Abel Prize* (`Q188184`), *Ray (optics)* (`Q633620`), *Universe* (`Q1`) | **(b)** | An award, a physics/optics concept, and physical cosmology (`Q1`) — none belongs in `maths_terms`. | All three leaked into `maths_terms`: *Abel Prize* → `InformalObject`; *Ray (optics)* → `DefinedObject`; *Universe* → `DefinedObject`! Classifier/Wikidata filter bug. | **TYPE B** |
| **Q30** | *Area*, *Distance*, *Radius*, *One-dimensional space*, *AKS primality test* | **(b)** | All five are quintessential mathematical terms (geometric measure, metric, radius, $\mathbb{R}^1$, polynomial-time primality algorithm). | All five dropped into `irrelevancies` (`reason = "No mathematical domain signals"`, `conf = 0.88`)! Over-aggressive irrelevancy filter. | **TYPE B** |

### Suite 5 — Axioms vs Defining Conditions & `DefinitionKind` Semantics

| # | Term(s) | Expert Answer | Mathematical Justification | Current C# Model & 306-Term DB Implication | Verdict |
|---|---|---|---|---|---|
| **Q31** | *Prime ideal* (`Q863912`) defining conditions | **(b)** | $P \neq R$ and $ab \in P \Rightarrow a \in P \lor b \in P$ are **defining conditions** (`ByProperty`), not structure axioms (`ByAxiomatisation`). | Stored with `DefinitionForm.FormalAndAxiomatised`, `ax=2`, and `DefinitionKind.ByAxiomatisation`! Model has `Axioms` on `MathsTerm` but no separate `DefiningConditions`, so the extractor dumps bulleted defining conditions into `Axioms`. | **TYPE A + B** |
| **Q32** | *Real number* (`Q12916`) definitions | **(d)** | $\mathbb{R}$ has both axiomatic (complete ordered field) and constructive (Dedekind cuts / Cauchy sequences) definitions. | `FormalAndAxiomatised`, `ax=3`, defs: `[Informal(Lead), ByAxiomatisation(Axiomatic approach), ByAxiomatisation(Dedekind completeness), ByConstruction(Construction from the rational numbers)]`. Multi-definition model shines here! | **MATCH** *(on `Definitions`; note Q2 Type A still applies to `TermKind`)* |
| **Q33** | *Topological space* (`Q179899`) definitions | **(b)** | Primary open-set axiomatisation plus equivalent characterisations via neighbourhoods, closed sets, etc. | `FormalAndAxiomatised`, `ax=3`, defs: `[Informal(Lead), ByAxiomatisation(Definition via open sets), ByEquivalence(Definition via neighbourhoods), ByEquivalence(Definition via closed sets), ByEquivalence(Other definitions)]`. Textbook perfection! | **MATCH** |
| **Q34** | *Cauchy sequence* (`Q217847`) definition kind | **(b)** | Defined by a formal $\varepsilon$-$N$ predicate (`ByProperty`), not by construction. | `DefinedObject`, `Formal`, defs: `[ByConstruction(Lead), ByConstruction(...), ByConstruction(...)]`. Self-matched `"Cauchy sequence"` inside `ConstructionTextRegex` (known extractor bug). | **TYPE B** |
| **Q35** | *Natural number* (`Q21199`) definitions | **(b)** | Characterised both by Peano axioms (`ByAxiomatisation`) and von Neumann set-theoretic construction (`ByConstruction`). | `FormalAndAxiomatised`, `ax=5`, defs: `[Informal(Lead), ByConstruction(Set-theoretic definition), ByAxiomatisation(Peano axioms)]`. Multi-definition model nails it! | **MATCH** *(on `Definitions`; note Q2 Type A still applies to `TermKind`)* |
| **Q36** | *Hilbert's Nullstellensatz* (`Q1068976`) definition | **(b)** | Has a famous formal theorem statement ($I(V(J)) = \sqrt{J}$), not merely an informal gloss. | `TermKind.Theorem`, `InformalOnly`, defs: `[Informal(Lead)]`. Extractor missed the formal statement section. | **TYPE B** |

### Suite 6 — Consistency & Ontological Invariant Stress-Tests

| # | Term(s) | Expert Answer | Mathematical Justification | Current C# Model & 306-Term DB Implication | Verdict |
|---|---|---|---|---|---|
| **Q37** | *$0$*, *$-1$*, *One half*, *Square root of 2*, *Pi*, *E* | **(a)** | All six are unique particular numbers / mathematical constants. | Split inconsistently: *$0$* → `InformalObject`; the other 5 → `DefinedObject` (and lumped with general classes like `Manifold`). Both lacks `MathsConstant` AND suffers from the `InformalObject`/`DefinedObject` extraction coupling. | **TYPE A** |
| **Q38** | *One-dimensional space*, *Two-dimensional space*, *Three-dimensional space*, *Real coordinate space* | **(b)** | All four belong to the exact same ontological family of canonical Euclidean/coordinate spaces. | Scattered across **4 completely different destinations**: `Irrelevancy` (*One-dimensional space*), `AxiomatisedStructure` (*Two-dimensional space*), `InformalObject` (*Three-dimensional space*), `DefinedObject` (*Real coordinate space*)! | **TYPE A + B** |
| **Q39** | *Finite group*, *Lie group*, *Finite field*, *Algebraically closed field*, *Complete metric space* | **(b)** | Every single one is a **qualified / specialised subclass of an axiomatised structure**. | Split inconsistently: `AxiomatisedStructure` (*Finite field*, *Complete metric space*) vs `DefinedObject` (*Finite group*, *Lie group*, *Algebraically closed field*)! No principled rule in current model. | **TYPE A** |
| **Q40** | *Identity element* (`Q185813`) | **(b)** | A distinguished element defined relative to a binary operation $(S, *)$, NOT a theorem. | `TermKind.Theorem`, `Formal`, `op=1`, defs: `[Informal, FormalStatement(Definitions)]`. Pure classifier bug! | **TYPE B** |

---

## Part 3 — Quantitative Scorecard & Root-Cause Diagnosis

### Scorecard Across All 40 Questions

| Suite | Questions | `MATCH` | `TYPE A` (Model Gap) | `TYPE B` (Classifier/Extractor) | `TYPE A + B` (Both) |
|---|---:|---:|---:|---:|---:|
| 1. Objects, Constants, Substructures & Structures | 10 | 1 | 5 | 0 | 4 |
| 2. Propositions, Conjectures, Paradoxes & Proofs | 6 | 1 | 4 | 0 | 1 |
| 3. Operations, Morphisms, Relations & Properties | 8 | 1 | 1 | 3 | 3 |
| 4. Meta-Maths & Domain Boundaries | 6 | 0 | 1 | 4 | 1 |
| 5. Axioms vs Defining Conditions & `DefinitionKind` | 6 | 3 | 0 | 2 | 1 |
| 6. Consistency & Invariant Stress-Tests | 4 | 0 | 2 | 1 | 1 |
| **Total** | **40** | **6 (15%)** | **13 (32.5%)** | **10 (25%)** | **11 (27.5%)** |

> [!IMPORTANT]
> **Key Verdict:** Out of 40 mathematically targeted diagnostic questions, **24 (60%)** expose a genuine **Type A Domain-Model Gap** (`13` pure Type A + `11` Type A+B), while **21 (52.5%)** expose a **Type B Classifier/Extractor Bug** (`10` pure Type B + `11` Type A+B).  
> Meanwhile, our **multi-definition extension** (`MathsDefinition` + `DefinitionKind`, tested in Q32, Q33, Q35) is a **clear success**: it captured *Real number* (`ByAxiomatisation` + `ByConstruction`), *Topological space* (`ByAxiomatisation` + 3 `ByEquivalence`), and *Natural number* (`ByConstruction` + `ByAxiomatisation`) faithfully!
>
> **Bottom line:** We have **NOT yet arrived at the right top-level `TermKind` domain model**, even though our multi-definition layer (`MathsDefinition`) and Wikidata infrastructure are already on solid ground. Improving the classifier further *before* fixing the Type A domain-model gaps would be optimising against an inconsistent ontology.

---

### The 7 Root-Cause Domain-Model Gaps (Type A)

1. **`InformalObject` vs `DefinedObject` couples *ontology* to *extraction luck*.**  
   *Composite number*, *Twin prime*, *Mersenne prime*, *Algebraic number*, *Transcendental number*, *Elliptic curve*, *Empty set*, *0*, *Ring of integers*, and *Noetherian scheme* are all formally defined in mathematics, yet landed in `InformalObject` merely because Wikipedia's lead prose didn't match our formal-definition regex. *InformalOnly* is a property of **what we extracted** (`DefinitionForm`), NOT the ontological kind of the mathematical concept! (Truly primitive/umbrella notions like *Number*, *Quantity*, *Shape*, *Space* can be tagged via an orthogonal `IsUmbrellaOrPrimitive` flag or `Definability` property, without falsely branding *Composite number* or *Empty set* as "informal objects".)

2. **`AxiomatisedStructure` conflates 3 mathematically distinct things — and splits qualified structures inconsistently.**  
   Currently `AxiomatisedStructure` holds: (i) *classes of structures with many models* (`Group`, `Ring`, `Topological space`, `Matroid`), (ii) *unique canonical number systems* ($\mathbb{N}, \mathbb{Z}, \mathbb{Q}, \mathbb{R}, \mathbb{C}$), and (iii) *axiom systems & individual postulates* (`Peano axioms`, `ZFC`, `Parallel postulate`, `Law of excluded middle`). Meanwhile, *qualified structures* (`Commutative ring`, `Noetherian ring`, `Finite group`, `Lie group`, `Finite field`, `Algebraically closed field`, `Complete metric space`) split arbitrarily between `AxiomatisedStructure` and `DefinedObject`.

3. **No category for *Unique Canonical Objects / Constants* vs *General Classes* vs *Qualified Substructures*.**  
   $\pi, e, \varphi, \sqrt{2}, 0, -1, \tfrac{1}{2}, \emptyset, \mathbb{N}, \mathbb{Z}, \mathbb{Q}, \mathbb{R}, \mathbb{C}$ are unique mathematical objects/constants (up to identity or canonical isomorphism). *Prime number*, *Manifold*, *Polynomial* are general classes. *Prime ideal*, *Ideal*, *Basis*, *Identity element* are qualified substructures/elements defined relative to an ambient structure.

4. **`MathsTheorem` conflates 4 distinct categories: Proved Theorems, Open Conjectures, Paradoxes, and Proofs / Proof Methods.**  
   Labelling *Goldbach's conjecture*, *P versus NP problem*, *Russell's paradox*, *Wiles's proof of FLT*, and *Cantor's diagonal argument* all as `Theorem` is mathematically false to a working mathematician.

5. **Maps & Morphisms have no unified home.**  
   *Morphism*, *Functor*, *Isomorphism*, *Homeomorphism*, *Natural transformation*, *Function*, *Embedding*, and *Measure* scattered across **4 different `TermKind`s** (`DefinedObject`, `Relationship`, `AxiomatisedStructure`, `Theorem`, plus `Property` for *Measure*) because our model jumps directly from `Operation` to `Relationship` with no `Map` / `Morphism` category.

6. **Individual Axioms and Axiom Systems have no dedicated home.**  
   *Parallel postulate* (`AxiomatisedStructure`), *Axiom of choice* (`Theorem`), *Axiom of infinity* (`InformalObject`), and *Peano axioms* / *ZFC* (`AxiomatisedStructure`) have nowhere accurate to live.

7. **Structure `Axioms` are conflated with *Defining Conditions* — and Meta-Mathematical Concepts have no home.**  
   - Putting bulleted defining conditions of *Prime ideal*, *Maximal ideal*, *Basis*, *Homeomorphism*, and *Function* into `MathsTerm.Axioms` makes the database falsely imply that a *Prime ideal* or *Homeomorphism* is an axiomatised structure (`ByAxiomatisation`).
   - Meta-mathematical terms (*Axiom*, *Theorem*, *Conjecture*, *Definition*, *Formal system*, *Axiomatic system*, *Mathematical proof*, *Consistency*) are neither mathematical objects nor historical trivia; they need a clean meta-mathematical home.

---

### Top Type B Classifier & Extractor Bugs Found in the 306-Term Crawl

Even independent of the domain-model refactor, the 306-term audit caught clear, high-impact bugs:

- **False `Irrelevancy` drops (9 maths pages dropped):** `Area`, `Distance`, `Radius`, `Proposition`, `One-dimensional space`, `AKS primality test`, `Miller–Rabin primality test`, `RSA cryptosystem`, `Theory of categories` (all dropped with `"No mathematical domain signals"`).
- **Non-maths leaks into `maths_terms`:** `Abel Prize` (award `Q188184`), `Ray (optics)` (physics `Q633620`), `Universe` (cosmology `Q1`), `Natural language` (linguistics `Q33742`), `Semantics (programming languages)` (CS `Q1437428`), `Straightedge` (tool `Q354733`), `Erlangen program` (`OtherTopic`), `Largest known prime number` (`OtherTopic`), `Grothendieck's relative point of view` (`OtherTopic`).
- **False `maths_areas`:** `Hecke algebra` (a mathematical structure/object, not a branch), `Quasi-empiricism in mathematics` (`OtherTopic`), `Language of mathematics` (`OtherTopic`).
- **Specific misclassifications:** `Inner product space` → `Operation` (matched `"product"`), `Identity element` → `Theorem`, `Natural transformation` → `Theorem`, `Perpendicular` & `Parallel (geometry)` → `InformalObject` (should be `Relationship`), `Logical consequence` → `Operation` (should be `Relationship`), `Axiomatic system` scraped 9 spurious axioms from timeline/discussion sections.
- **Extractor / `DefinitionKind` misses:** `Cauchy sequence` self-matched `"Cauchy sequence"` in `ConstructionTextRegex`, `Hilbert's Nullstellensatz` missed its formal statement (`InformalOnly`), `Composite number` & `Elliptic curve` missed formal definitions (`InformalOnly`).

---

## Part 4 — Proposed Domain Model v2 (For Review & Approval)

Before changing any C# models, here is a clean, mathematically faithful **v2 taxonomy** designed specifically to eliminate **all 24 Type A failures** while staying compact, intuitive, and easy for both heuristics and LLMs/Wikidata to classify accurately.

### 1. Orthogonal Axes (Instead of Conflating Everything Into `TermKind`)

| Axis | Purpose | Values |
|---|---|---|
| **Ontological Kind** (`TermKind` v2) | What the concept *is* in mathematics (independent of Wikipedia prose quality) | See 10-kind table below |
| **Definability / Extraction Form** (`DefinitionForm`) | What definition forms were extracted from Wikipedia (`InformalOnly`, `Formal`, `Axiomatised`, `FormalAndAxiomatised`), plus an optional `bool IsUmbrellaOrPrimitive` flag for genuinely informal umbrella concepts (`Number`, `Shape`, `Space`, `Quantity`) | Orthogonal to `TermKind`! |
| **Definition Clauses** (`MathsDefinition`) | Multiple definitions per term, distinguishing **`Axioms`** (only for structures & axiom systems) from **`DefiningConditions`** (for objects, substructures, morphisms, properties) | Existing `DefinitionKind` enum (9 values) |

### 2. Proposed `TermKind` v2 (10 Clean Mathematical Kinds)

| # | Proposed `TermKind` v2 | Sub-tag / Role (optional enum) | Mathematical Scope & Examples from 306-Term Crawl | Type A Gaps Fixed |
|---|---|---|---|---|
| 1 | **`MathsStructure`** | `Core` vs `QualifiedSubclass` | Classes of mathematical structures defined by signature + axioms, **including qualified subclasses**: `Group`, `Ring`, `Commutative ring`, `Noetherian ring`, `Field`, `Finite field`, `Algebraically closed field`, `Vector space`, `Inner product space`, `Topological space`, `Complete metric space`, `Lie algebra`, `Lie group`, `Finite group`, `Matroid`, `Category`, `Module`, `Monoid`. | Fixes Q6, Q18, Q39 |
| 2 | **`CanonicalObject`** *(or `MathsConstant`)* | `NumberSystem` / `Constant` / `CanonicalSpace` | Unique mathematical objects (unique up to identity or canonical isomorphism): $\mathbb{N}, \mathbb{Z}, \mathbb{Q}, \mathbb{R}, \mathbb{C}$, $\emptyset$, $0, -1, \tfrac{1}{2}, \sqrt{2}, \pi, e, \varphi, i$, *Euclidean plane*, *Euclidean space*, *Real coordinate space*, *1D/2D/3D space*. | Fixes Q2, Q4, Q5, Q37, Q38 |
| 3 | **`MathsObject`** | `Class` vs `SubstructureOrElement` | Formally definable (or primitive umbrella) classes of objects & qualified substructures/elements: `Prime number`, `Composite number`, `Elliptic curve`, `Manifold`, `Scheme`, `Polynomial`, `Cauchy sequence`, `Prime ideal`, `Ideal`, `Maximal ideal`, `Basis`, `Identity element`, `Number`, `Shape`, `Space`. | Fixes Q1, Q7, Q10, Q40 |
| 4 | **`AxiomOrSystem`** | `SingleAxiom` vs `AxiomSystem` | Individual axioms/postulates & formal axiom systems: `Parallel postulate`, `Axiom of choice`, `Axiom of infinity`, `Law of excluded middle`, `Peano axioms`, `Zermelo–Fraenkel set theory`. | Fixes Q8, Q9, Q16 |
| 5 | **`MathsProposition`** | `Theorem` / `Conjecture` / `Paradox` / `IdentityOrLaw` | Named mathematical statements with explicit epistemic status: `Fermat's Last Theorem` (`Theorem`), `Hilbert's Nullstellensatz` (`Theorem`), `Goldbach's conjecture` & `P versus NP problem` (`Conjecture`), `Russell's paradox` (`Paradox`). | Fixes Q11, Q12, Q13 |
| 6 | **`ProofOrMethod`** | `NamedProof` / `ProofTechnique` / `Algorithm` | Named proofs, proof methods, and mathematical algorithms: `Wiles's proof of FLT`, `Cantor's diagonal argument`, `Mathematical induction`, `Trial division`, `AKS primality test`, `Numerical method`. | Fixes Q14, Q15 |
| 7 | **`MathsOperation`** | — | Operations, operators, and algebraic/analytic constructions: `Addition`, `Multiplication`, `Exponentiation`, `Dot product`, `Function composition`, `Integral`, `Derivative`, `Direct product`, `Localization`. | Keeps Q17 clean |
| 8 | **`MathsMorphism`** *(or `MathsMap`)* | `MapConcept` / `StructureMorphism` / `HigherMorphism` / `NamedFunction` | Maps, functions, and structure-preserving morphisms: `Function`, `Morphism`, `Isomorphism`, `Homeomorphism`, `Embedding`, `Functor`, `Natural transformation`, `Measure`, `Geometric transformation`, `Riemann zeta function`, `Continuous function`. | Fixes Q19, Q20, Q21, Q22 |
| 9 | **`MathsRelation`** | — | Truth-valued $n$-ary mathematical relations: `Subset`, `Inequality`, `Equivalence relation`, `Partial order`, `Perpendicular`, `Parallel (geometry)`, `Proportionality`, `Logical consequence`. | Fixes Q23, Q24 |
| 10 | **`MathsProperty`** | — | Unary mathematical predicates & invariants: `Associative property`, `Closure`, `Parity`, `Invariant`, `Dimension`, `Curvature`, `Continuity`, `Compactness`. | Keeps properties crisp |

*(Plus **`MetaMathsConcept`** — either as a dedicated 11th `TermKind` or as a typed sub-bucket of `OtherTopic` — for meta-mathematical/logical concepts like `Axiom`, `Theorem`, `Conjecture`, `Definition`, `Formal system`, `Axiomatic system`, `Theory (mathematical logic)`, `Mathematical proof`, `Formal proof`, `Consistency`, `Mathematical object`, `Mathematical structure`. Fixes Q25, Q26.)*

### 3. Re-Scoring the 40-Question Quiz Under Domain Model v2

Under Domain Model v2 (assuming clean classification):
- All **24 Type A domain-model gaps** across Suites 1–6 are **eliminated (`0` remaining Type A gaps)**!
- Every paired-consistency invariant (Q6, Q9, Q20, Q37, Q38, Q39) becomes **structurally enforceable by the type system itself**.

---

## Open Design Questions for Your Sign-Off

Before we refactor any C# models or touch the classifier/SQLite schema, please review the quiz and confirm your preference on these three design choices:

1. **`CanonicalObject` (`NumberSystem` / `Constant` / `CanonicalSpace`)**: Do you want canonical objects like $\mathbb{Z}, \mathbb{R}, \emptyset, \pi, e, 0$ in their own `TermKind.CanonicalObject` (recommended — cleanly answers Q2/Q4/Q5/Q37), or as a flag/sub-enum on `MathsObject`?
2. **`MetaMathsConcept`**: Should meta-mathematical concepts (`Axiom`, `Theorem`, `Formal system`, `Axiomatic system`, `Mathematical proof`, `Consistency`) live in `maths_terms` as an 11th `TermKind.MetaConcept`, or in `other_topics` (keeping `maths_terms` strictly first-order mathematical entities)?
3. **Sub-tags vs Flat `TermKind`**: Do you prefer compact sub-enums on records (e.g., `MathsProposition.Status = Theorem | Conjecture | Paradox | Identity`, `AxiomOrSystem.Scope = SingleAxiom | AxiomSystem`, `MathsStructure.IsQualifiedSubclass`), or flatter top-level `TermKind` values?
