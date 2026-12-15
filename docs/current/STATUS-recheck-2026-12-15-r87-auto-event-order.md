## Typed state binding local event order · R87 · 2026-12-15

The typed `BehavioralStateEquation.Bind` and `BindPackedResults` paths now assign a deterministic per-block local diagnostic order to state reads, compute instructions, and return-site writes when the caller supplied no order. Caller-provided order remains untouched so malformed or partial explicit order still refuses. This index is not timing, scheduling, or cycle evidence. State writes remain projected after the terminator and use unique order values across committed targets.

A held-out non-8080 short-circuit transition traversed the shared Roslyn CFG → typed BIR → state binding → event projection path. The focused run compared BIR with compiled C# and an independent formula over 1,048,576 vectors; all six branch predicates, state version 17→18, swapped-predicate mutation detection, and guarded-division refusal without fault semantics passed. The full `BehavioralMultiResultPrototype` runner and `PublicFrontend` runner passed after the ordering fix. PublicFrontend build emitted 1,020 warnings and 0 errors. An initial full run found a test assertion expecting terminator-last despite the established write-last contract, and an existing shared-read mutation that cloned duplicate effect orders; both fixtures were corrected and the final full run passed.

Commands on SDK `11.0.101`:

- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore -v:q` — exit 0, 0 warnings, 0 errors.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build -- --typed-packed-state-only` — exit 0.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build` — exit 0; full diagnostic runner including memory/alias checks and synthetic materializer fixtures.
- `dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-restore -v:q` followed by matching `dotnet run ... -c Release --no-build` — exit 0/0; 1,020 build warnings, 0 errors.

Core HEAD/dirty inventory remains `EvidenceUnavailable`: `git rev-parse HEAD` and `git status --short` fail in this host with `-1073741801`. No admission change: `DiagnosticOnly/NotAdmitted`; canonical HWIR/RTL not claimed by this slice, RTL `NotRun`, Source→RTL `Unmapped`, UIv2 loader `NotRun`. Qualification remains M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`. This change postdates R59; R59 remains immutable historical custody evidence.
