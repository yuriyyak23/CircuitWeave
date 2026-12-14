# R41 partial-overlap memory-window recheck — 2026-12-14

## Scope and repository state

- Core HEAD: `b6040c78300279ca1a3e96d56e6e572499612f63`.
- Core worktree before this slice: clean. Current changes are the source-derived fixture/projection and current status/semantic ledger updates.
- SDK: `11.0.101`; `global.json` uses `rollForward=disable`.
- Scope: diagnostic-only source-to-state experiment in `CircuitWeave.CWINT06.BehavioralMultiResultPrototype`. No shared production reader, schema, admission rule, or `hwir/v0.1` change.

## Slice

R41 binds the exact non-8080 source method `Fixture.ExchangeWindow(byte[] backing, int readIndex, int writeAddress, byte value)` to an ordered left-view read, explicit right-view bounds check, right-view write, and left-view read. The fixture supplies one backing region with left window `[0,4)`, right window `[1,3)`, and `MayAlias`. The projection checks bound parameter symbols, source operation order, exact guard constants, `IndexOutOfRangeException` constructor/type, indexed receiver and indices, and normalized source-body pin.

The compiled method, typed effect/memory evaluator, and an independent byte-array update oracle agree over 2,048 valid combinations (`readIndex` 0..3, physical `writeAddress` 1..2, byte value 0..255). Four boundary cases compare the two left-view read faults and two right-view logical write faults. Checks include returned value, pre-write SSA, final shared backing and both view images, memory versions, operation trace, input immutability, and fault snapshots. Four source mutations (lower bound, upper bound, write index, read index) refuse projection.

The observer records the explicit source guard as a `BoundsCheck` effect label. The current typed evaluator has no separate bounds-check opcode: a logical right-view write fault occurs during `WriteMemory`, after the prior left-view read. The agreement therefore covers this fixture's source shape and observed order, not a general typed bounds-check operation.

This establishes one explicitly supplied partial-overlap fixture only. It does not infer aliasing, offsets, extents, allocation identity, source-wide effects, timing, or production memory semantics. ADR-0020 memory admission remains `Blocked`; canonical HWIR and RTL remain `NotRun`.

## Commands and results

Run from `C:\Users\Yuriy\Desktop\CircuitWeave-main`:

```powershell
dotnet restore tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj
dotnet build tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore
dotnet run --project tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
```

Exit codes: restore `0`, Release build `0` (0 warnings, 0 errors), full target runner `0`. The runner reported R41 `validCases=2048`, `boundaryFaultCases=4`, and `disposition=DiagnosticOnly; productionMemoryAdmission=Blocked`; all existing checks in the target runner also passed. Captured output: `TempEnv/current-head-r41-runner.log`, 14,134 bytes, SHA-256 `93caedfd78c05181231dab8440c409876005fbec626a28912777d136f3602d65`.

## Pins

- `RoslynByteArrayWindowProjection.cs`: 8,056 bytes, SHA-256 `a295b652ab7299cb3e35ccf83eefa4edd3da3dae315306f68937eee5878f105c`.
- `BehavioralEffectTransitionPrototypeChecks.cs`: 106,524 bytes, SHA-256 `33fc878e05357e997defd7d3203deb06c648a8b26962bac2457091481dd3be72`.
- Normalized fixture body SHA-256: `90211020044479e296e7b1cca328efc1421fc6fb69cb4c5d0733de840ccf11fe`.
- SDK pin: `11.0.101`.

The output log is local ignored evidence; this Markdown receipt records its exact bytes and digest. No external acceptance or admission is implied.
