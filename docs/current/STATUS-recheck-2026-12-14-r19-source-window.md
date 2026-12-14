# R43 source-derived memory-window range recheck — 2026-12-14

## Scope and repository state

- Core HEAD: `b6040c78300279ca1a3e96d56e6e572499612f63`.
- SDK: `11.0.101`; `global.json` pins that SDK with `rollForward=disable`.
- Scope: diagnostic-only extension of the R41 non-8080 source/effect window fixture. The right view offset/length are derived from the exact C# guard instead of supplied independently to the projection.
- No production reader, schema, BIR/HWIR contract, admission policy, or ToolBridge route changed.

## Slice

`RoslynByteArrayWindowProjection.TryBuild` recognizes only the exact guard form `writeAddress < lower || writeAddress > upper` on the bound `int` parameter, with the true branch throwing `IndexOutOfRangeException` before the indexed store. It derives the accepted inclusive physical address interval `[lower, upper]` and maps that to right-window offset `lower` and length `upper - lower + 1`. Negative, reversed, or out-of-cap bounds refuse; the diagnostic finite extent cap is 16. The same source array parameter must be used for left read, right write, and final left read.

The model now receives the derived right offset and length. For the pinned source (`lower=1`, `upper=2`) it models left extent `[0,4)` and right extent `[1,3)`. The left backing extent of four bytes and the `MayAlias` relation remain explicit fixture premises. The successful oracle vectors use a non-null four-byte array and an in-range `readIndex`; the guard does not prove backing length, nullness, or read-index validity.

Compiled C#, the typed memory evaluator, and an independent array oracle agree on 2,048 valid combinations and four boundary faults. Nine refusals cover wrong store index/receiver, wrong read index, `&&`, inclusive comparison, reversed guard order, negative lower bound, oversized upper bound and missing guard. Two additional valid source mutations change the derived geometry (`[0,3)` and `[1,4)`), confirming that the output follows the source constants rather than a separately supplied window. The evaluator's logical right-view write failure remains reported by `WriteMemory` after the preceding left-view read; there is no general `BoundsCheck` opcode or exception-CFG claim.

This derives one exact guard's write interval only. It does not infer array length, allocation identity across distinct parameters, null behavior, arbitrary range arithmetic, general alias provenance, or production memory semantics. ADR-0020 memory admission remains `Blocked`; canonical HWIR/RTL remain `NotRun`.

## Commands and results

The projection receives the fixture's explicit backing extent (`4`) and refuses a derived upper bound that falls outside it. This prevents a source guard from being treated as proof of the array allocation size; the extent remains a fixture premise.

Run from `C:\Users\Yuriy\Desktop\CircuitWeave-main`:

```powershell
dotnet restore tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj
dotnet build tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore
dotnet run --project tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
```

Exit codes: restore `0`, Release build `0` (0 warnings, 0 errors), complete target runner `0`. The R43 marker reports `validCases=2048`, `boundaryFaultCases=4`, `rightWindowBounds=source-derived`, `leftExtent=fixture-supplied:4`, and `guardAndIndexRefusals=10`. The ten refusals cover wrong store index/receiver, wrong read index, `&&`, inclusive comparison, reversed guard order, negative lower bound, upper bound beyond the 16-byte cap, upper bound outside the explicit four-byte fixture extent, and missing guard. Captured full output: `TempEnv/current-head-r43-runner.log`, 15,764 bytes, SHA-256 `808c60af2f02216fa1b74bb11fd11b1662a35348b71428de3f701f7c3d48df91`.

## Pins

- `RoslynByteArrayWindowProjection.cs`: 8,605 bytes, SHA-256 `212527a8fec4a66e7d23fe336002bea23c8bcad962caba013d97fa605fd129da`.
- `BehavioralEffectTransitionPrototypeChecks.cs`: 108,917 bytes, SHA-256 `84dc056cd90460d3eda48b98f9d33ba94af4be9e9b6006a20bd73cf9b6e46561`.
- Normalized fixture body SHA-256: `90211020044479e296e7b1cca328efc1421fc6fb69cb4c5d0733de840ccf11fe`.
- SDK pin: `11.0.101`.

The log is local ignored evidence; this Markdown receipt records its size and digest. No external acceptance or admission is implied.
