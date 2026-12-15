# R58 · typed packed state targets and versions · 2026-12-15

## Revision and toolchain

Core branch ref and final HEAD reflog identify `c5b4faca7bf61bd81673c177213b1a4691cd0695`. Bundled Git `status` still exits `-1073741801`, so complete dirty inventory is `EvidenceUnavailable`; the known edits are listed below. `global.json` pins SDK `11.0.101` with roll-forward disabled, and `dotnet --version` returned `11.0.101`. HardwareBridge parent ref/reflog remain `891c1ecfdea25e6bdf56b9a3b9c342bd5a56269c`; its dirty inventory likewise remains `EvidenceUnavailable`.

Known Core edits: `BehavioralStateEquation.cs`, `PackedClockedTransition.cs`, `BehavioralTypedPackedStateTargetChecks.cs`, `Program.cs`, `STATUS.md`, this receipt, and `08_SEMANTIC_SLICES.md`. No clean dirty-file inventory can be claimed.

## Typed multi-result state target slice

Added an explicit-target overload for the existing one-block pure packed multi-result binder. Ordered targets must uniquely identify each result/current-state formal and exactly match its scalar type; negative and overflowing versions refuse. Reads inherit each target's current version, writes advance to its next version, and shared SSA reads are represented once by the event projector. The legacy name-based binder remains available. `PackedClockedTransition` now consumes the typed commit and checks target identity, type, and version before register construction.

The non-8080 `Fixture.Pair(byte delta, byte tag, ushort count, byte sample)` fixture has semantic SHA-256 `c27306834b799009bf014e74ede165ed70dcab01ddf244e265ba8e76cffeb271`. Compiled source matched the independent modulo-u16/XOR oracle for 327,680 comparisons; ordered `count@7→8` and `mix@12→13` writes, shared read reuse, and identity/type/formal/version/overflow refusals passed.

Commands on SDK `11.0.101`:

```powershell
dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release -v:q
# exit 0; 1,020 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build
# exit 0; full diagnostic runner passed
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build
# exit 0; public memory, clocked transition, BIR and schedule checks passed
```

Disposition: `DiagnosticOnly/NotAdmitted`. This does not generalize packed binding beyond a single pure block or add CFG joins, helper/fault, memory, timing, ROM, HWIR admission, or RTL. Capture remains `NotEstablished`; HWIR/RTL are `NotRun`. No canonical schema or strict reader refusal changed.
