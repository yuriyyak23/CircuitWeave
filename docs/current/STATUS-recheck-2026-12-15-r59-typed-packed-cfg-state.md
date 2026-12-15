# R59 · typed packed state commits across acyclic CFG joins · 2026-12-15

## Revision and toolchain

Core branch ref and final HEAD reflog identify `c5b4faca7bf61bd81673c177213b1a4691cd0695`. Bundled Git `status` exits `-1073741801`, so complete dirty inventory is `EvidenceUnavailable`. SDK pin is `11.0.101` with roll-forward disabled.

Known R59 files: `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateEquation.cs`, `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralTypedPackedStateTargetChecks.cs`, `docs/current/STATUS.md`, this receipt, and `docs/roadmap/unified-refactoring/08_SEMANTIC_SLICES.md`. R58's earlier dirty changes remain present; this is not a complete repository inventory.

## Slice and regression

Extended the explicit typed-target packed binder from a single return block to bounded acyclic multi-result CFGs. It validates ordered result selectors at every return site, formal/target/result scalar types, operation profile/signatures, definition/use availability, typed predecessor maps and reachability. State reads are collected through instruction operands and predecessor-indexed block arguments; each target retains its current version and commits once to its next version at all return sites. Cycles, unreachable blocks, incomplete selectors, malformed SSA and wrong-predecessor phi values refuse. The legacy name-based compatibility binder remains single-block. The packed clocked extraction call site still constructs a single-block boundary.

The non-8080 `CfgFixture.Pair(bool, ushort, byte)` fixture has semantic SHA-256 `ddc1e4b50034e9a898c30348eb85a63a40cc3979754adea7e0b3e99bc957ce84`. Its four-block CFG has two predecessor-sensitive merge arguments. A source-compiled C# oracle and independent BIR path evaluator agreed over 131,072 inputs; `count@20→21` and `mix@40→41` commits, a missing-selector refusal and a type-compatible swapped-predecessor refusal passed. During the added validation, a regression was found: the available-value set for a single-predecessor block aliased and mutated its predecessor's set, making sibling-branch SSA values appear available. Each block now receives its own set; the wrong-predecessor mutation reproduces the old weakness and now refuses.

The follow-on `CfgFixture.PairReturns(bool, ushort, byte)` keeps the same semantic SHA-256 and has two direct return sites without merge arguments. Both sites bind both ordered results and project two ordered state writes (`count@30→31`, `mix@50→51`). Compiled C# and an independent BIR path evaluator agree over 131,072 inputs. Missing and duplicate selector mutations at a return site both refuse. The current repository run confirmed `ddc1…ce84`; an older hash recorded in this receipt was stale and is corrected here.

R58's separate straight-line `Fixture.Pair` source remains pinned at SHA-256 `c27306834b799009bf014e74ede165ed70dcab01ddf244e265ba8e76cffeb271`, with 327,680 comparisons and the typed version checks passing.

## Verification

On SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build -- --typed-packed-state-only
# exit 0; CFG join and two-return cases, each 131,072 comparisons; missing and duplicate return selector refusals
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build
# exit 0; full diagnostic runner and old-profile checks passed
dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release -v:q
# exit 0; 1,020 warnings, 0 errors
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build
# exit 0
```

Disposition: `DiagnosticOnly/NotAdmitted`. Acyclic joins are now projected for the internal typed packed boundary; loops/recurrences, helper/fault/time/memory/ROM behavior, generic producer admission, canonical HWIR, RTL and publication are outside this slice. Capture remains `NotEstablished`; HWIR/RTL are `NotRun`. No schema or strict reader behavior changed.
