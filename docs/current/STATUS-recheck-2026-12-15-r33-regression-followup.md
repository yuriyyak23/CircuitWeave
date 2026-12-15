# R33 · regression follow-up · 2026-12-15

## Snapshot and toolchain

Core HEAD ref and HEAD reflog still identify `990cedeed40ca7cc86ea9cda6d3d513867da734a`. The bundled Git CLI exits `-1073741801` for `git status --short`, so full dirty inventory remains `EvidenceUnavailable`; observed edits in this follow-up are the CWINT05 test, PublicFrontend test files, CWINT06 workflow, typed state test, and status receipts. SDK is pinned and installed as `11.0.101`. HardwareBridge production files were unchanged; its complete Git state remains unverified.

## CWINT05 · CFG mux regression

The existing CLI test failed because it required `MissingElse` to emit the literal shape `mux(choose,a,b)`, although the admitted graph uses normalized path predicates (`not`/`and`) and a mux on the merged predicate. The candidate was admitted, its exact symbol and `if-return.cs` source map matched, and canonical scalar HWIR validation passed. Replaced that exact-port assertion with a value oracle over 50 cases (`5` unsigned boundary values × two parameters × both condition values), while retaining admission, symbol, source-map, and HWIR-validation checks.

The nested-return case similarly encoded a specific tree-port relationship. Its admitted graph has two path-predicate muxes and passed 64 boundary comparisons (`4³`) against the independent unsigned branch formula plus canonical validation and exact symbol/source map. `MissingLeafElse` was also admitted; it now requires matching source map, validation and 64 oracle cases rather than a blanket refusal. `ContinueAfterIf` and `SideEffectBranch` remain strict refusal cases. This changes test expectations only; no frontend production code or profile admission was changed.

~~~powershell
dotnet build tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj -c Release --no-restore -v:q
# exit 0; final incremental build 4 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj -c Release --no-build --no-restore
# exit 0; full CLI integration and retained-handoff checks passed
~~~

Retained build log: `TempEnv/cwint05-r33-final-build.log`, 3,800 bytes, SHA-256 `76DBA86B2151B5A367ED7DA647EBFDCE6C71B90AEB39BAB8729DB822BBB1D2FB`. The exit-0 run log, taken immediately before adding pass-only summary lines, is `TempEnv/cwint05-r32-semantic4-run.log`, 25,966 bytes, SHA-256 `F0E31EB65839A7B004AC9DE22D013D0EBE88D9E1CE56FEAD72A1AB4ED3E8999C`. The final summary-line edit compiled in the build above; the full run was not repeated after that output-only edit. Net 10.0.15 targeting pack was unavailable, so the mixed-TFM capture case was explicitly `EvidenceUnavailable/NotRun`.

## Typed state versions · full regression

The typed binder now assigns each `ReadState` its declared target version, not only the write destination's version. The focused case checks `counter@7`, `mode@12`, write `7→8`, and refusal for wrong read type, duplicate/null targets, negative version, and version overflow. The full source-linked behavioral prototype passed after this change.

~~~powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore -- --typed-state-target-only
# exit 0; typed read/write version and refusal matrix passed
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
# exit 0; full source-linked prototype passed
~~~

Full run log: `TempEnv/r33-full-prototype-run.log`, 16,814 bytes, SHA-256 `0687501302A136BEC9E5CC9BD4990489FC01706ADEF897A07F9AE018F729F5D2`. Result remains `DiagnosticOnly/SyntheticOnly`; actual ADC and canonical HWIR/RTL production routes remain unestablished/not run.

## Public Frontend schedule coverage and CI

Added direct public `ProjectStraightLineSchedule` checks: a two-operation SSA graph preserves its producer dependency and result; a multi-block CFG refuses. Release build and complete PublicFrontend runner both exited `0`; the runner reports zero warnings/errors and `scheduler=NotRun`. The test is diagnostic projection coverage, not schedule feasibility. Added this project to `.github/workflows/cw-int-06-bounded-roslyn.yml` path filters and a new setup/restore/build/run job. The local project runner passed; the hosted workflow has not run (`NotRun`).

~~~powershell
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore
# exit 0
~~~

Run log: `TempEnv/r33-public-frontend-run.log`, 1,144 bytes, SHA-256 `82491A5C5443DFF35BE03B9B86C23DC71AB16F287A97D2B98943A9F2643CC3D7`.

## Remaining scope

- Actual ADC effect→canonical HWIR→pinned ToolBridge→RTL: `NotRun`; no safe pinned end-to-end route was run.
- Source→RTL: `Unmapped` for this change; no linked signed-v3 endpoint was produced.
- HB same-run target-input observer: local synthetic checks passed in R32, `CandidateOnly`; `CoreHlsCaptureEngineV1.CaptureAndBindWithResponse` has no direct fixture test, so engine request binding remains source-reviewed only and `NotEstablished`.
- Production universal capture and proof of actual Csc consumption: `NotEstablished`; M0-Q `Blocked`; M6-Q/M8-Q `NotRun`.
- Studio loader/native UI: `NotRun`; `CircuitWeave.Studio.WinUI` and Golden inputs were not accessed.
