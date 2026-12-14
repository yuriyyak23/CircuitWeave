# R45 typed Convert/Add operations in a versioned state path — 2026-12-14

## Scope and repository state

- Core HEAD: `b6040c78300279ca1a3e96d56e6e572499612f63` with uncommitted changes.
- SDK: `11.0.101`; `global.json` pins that SDK with `rollForward=disable`.
- Diagnostic-only extension of the test transition prototype. The fixture transition model is constructed explicitly and compared against separately compiled C# source and an independent formula; this is not a Roslyn source-to-effect projector.
- No production BIR/HWIR schema, reader, writer, admission policy, or ToolBridge route changed.

## Slice

Added `BehavioralEffectComputeBinding` for the diagnostic Add/Convert rows. It binds opcode, ordered operand IDs/types, result ID/type and conversion kind. `BehavioralEffectOperationCompatibilityChecks` uses the descriptor for static Add/Convert catalog properties; the ordered effect validator uses the same descriptor to check compute signatures before it enforces SSA availability and operation order. State operations continue through the shared R44 state binding.

The non-8080 fixture `Fixture.Step(ref ushort state, byte delta, bool enable)` has two paths. Both begin with `ReadState@v0`; hold returns that value without a write. Enabled execution follows explicit unchecked `ushort→byte` truncate, `byte→int` zero-extend for the low byte and delta, `int Add`, `int→ushort` truncate, `WriteState@v0→v1`, then `ReadState@v1`. The model's SSA definitions, operands, path predicate and versions are constructed explicitly; compiled C# execution and an independent formula are the semantic oracles.

All 65,536 initial `ushort` values × five boundary deltas `{0,1,127,254,255}` × both enable values matched (655,360 comparisons). The enabled int sum is bounded to 0..510, so this fixture does not establish general Add overflow behavior. Refusals cover wrong result/signature, wrong conversion operation, stale version, unknown target, reordered/use-before-definition effects and overlapping path predicates. A same-type changed Add operand remains structurally valid and is caught by the independent oracle. BooleanNot remains outside the Add/Convert catalog rows.

This does not establish general numeric conversion behavior, checked-context analysis, source extraction, general exception/fault semantics, timing/clock/commit behavior, production admission, canonical HWIR or RTL. The fixture pins one exact source method only.

## Commands and results

Run from `C:\Users\Yuriy\Desktop\CircuitWeave-main`:

```powershell
dotnet restore tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj
dotnet build tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore
dotnet run --project tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
```

Exit codes: restore `0`, Release build `0` (0 warnings, 0 errors), complete target runner `0`. The runner marker reports 655,360 comparisons, `holdVersion=0`, `activeVersion=1`, `typedCatalog=Add,Convert,ReadState,WriteState` and `mutationRefusals=passed`. Full output: `TempEnv/current-head-r45-runner.log`, 16,253 bytes, SHA-256 `1ca1c4936fe0be963922da6cdc025d3f25e7efca2a2093407114e399635af119`.

## Pins

- `BehavioralEffectTransitionPrototype.cs`: 74,021 bytes, SHA-256 `6745e94198ac8a62c48425aa96bc39627735f71e8b00f3c848279e5e379b9eb7`.
- `BehavioralEffectOperationCompatibilityChecks.cs`: 8,174 bytes, SHA-256 `2e9cfdcd79c041ae3e05736937d3b7ead599adfb71ec4efd27351276c1dda751`.
- `BehavioralEffectNumericStateTransitionChecks.cs`: 16,669 bytes, SHA-256 `d0d2edee7e1fc1bc3c096747fb7f3ce75dbfde06f76f48ee488d5705c6e28b5f`.
- `Program.cs`: 232,628 bytes, SHA-256 `4752fd779110ef5951315302c9224d3e8caaa809067e29c53bff66130815509f`.
- Fixture method semantic SHA-256: `0fbb4b005e08fd7ebec249c0b604eb6582a63fa96f786cbcb53ac3874a357206`.

The full log is local ignored evidence. This receipt binds the diagnostic fixture and test run; no external acceptance or admission is implied.
