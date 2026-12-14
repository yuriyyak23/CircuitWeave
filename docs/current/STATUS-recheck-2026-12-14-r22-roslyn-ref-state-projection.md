# R46 Roslyn-derived numeric ref-state transition — 2026-12-14

## Scope and repository state

- Core HEAD: `b6040c78300279ca1a3e96d56e6e572499612f63`; worktree has pre-existing and current uncommitted changes. This receipt adds no production schema or admission change.
- SDK: `11.0.101`; `global.json` pins that SDK with `rollForward=disable`.
- A test-only, exact-shape Roslyn `IOperation`/CFG projector replaces R45's manually assembled transition model. The projection is diagnostic and fixture-bound.

## Slice

For `Fixture.Step(ref ushort state, byte delta, bool enable)`, the projector checks the exact symbol, parameter roles/types, explicit state target, syntax-tree SHA, compiler diagnostics, top-level read/conditional/return shape, local types, conversion kinds and unchecked Add operands. It derives ordered `ReadState@v0 → TruncateU16ToU8 → ZeroExtendU8ToI32 ×2 → AddI32Unchecked → TruncateI32ToU16 → WriteState@v0→v1 → ReadState@v1`; the disabled path retains version 0.

The CFG must contain one direct enable branch. `ConditionKind` determines its true and false successors; a bounded reachability check requires the true edge to reach the unique assignment to the bound ref-state target and the false edge not to reach that write. Invocations refuse. Source mutations for inverted predicate, stale return and changed Add operand refuse projection; typed model mutations cover conversion/result type, signatures, state target/version, order/use-before-definition and predicate overlap. The independent compiled-source and formula oracle remains separate.

All 65,536 initial `ushort` values × five boundary deltas × both enable values match (655,360 comparisons). The Add input is bounded to 0..510; general overflow/checked semantics, arbitrary CFGs, helper/fault extraction and clock/commit behavior are outside this fixture.

## Commands and results

Run from `C:\Users\Yuriy\Desktop\CircuitWeave-main`:

```powershell
dotnet build tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --configuration Release --no-restore
dotnet run --project tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --configuration Release --no-build --no-restore
```

Exit codes: build `0` (0 warnings, 0 errors), complete target runner `0`. The runner's R46 marker reports the 655,360 comparisons and source/model mutation refusals. Log: `TempEnv/current-head-r46-runner.log`, 14,768 bytes, SHA-256 `0356B62C2990D52F8A05F50AB9A80F02EA96A35758F3296DF993A6CC3EF3454C`.

## Pins and disposition

- `RoslynNumericRefStateTransitionProjection.cs`: 16,390 bytes, SHA-256 `E9716E447A87060D2335BDB981A8ACD3E93D745652E92E22596B504CFC44308D`.
- `BehavioralEffectNumericStateTransitionChecks.cs`: 16,107 bytes, SHA-256 `CE40936E63764AD949125521200A07C087E61F5DD76EA0EBED943FCF83688CA6`.
- Method semantic SHA-256: `0fbb4b005e08fd7ebec249c0b604eb6582a63fa96f786cbcb53ac3874a357206`.

`DiagnosticOnly`; production BIR admission `NotAdmitted`, canonical HWIR/RTL `NotRun`. This receipt binds only this local test result and does not imply external acceptance.
