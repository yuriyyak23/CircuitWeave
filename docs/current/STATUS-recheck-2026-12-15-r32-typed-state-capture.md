# R32 · typed state target and capture recheck · 2026-12-15

## Revision and toolchain

Core branch ref and final HEAD reflog entry identify `990cedeed40ca7cc86ea9cda6d3d513867da734a`. The bundled Git CLI still exits abnormally for `git status`/`git rev-parse`; complete dirty state is `EvidenceUnavailable`. Known edits from this slice are in the typed BIR source, its diagnostic prototype test and the Core status/roadmap receipts. HardwareBridge Git state was not independently recovered. Both repositories use `global.json` SDK `11.0.101` with roll-forward disabled; `dotnet --version` returned `11.0.101`.

## Core · typed state target/version slice

Added `BehavioralStateTarget` (identity, scalar type, current version) and a typed overload in `BehavioralStateEquation.Bind`. It enriches one existing pure CFG/state binding, requires an exact target/type match, rejects duplicate target IDs and invalid/overflowing versions, records the target on its effect and advances its state write from current version to next version. Existing string-set binder and admission behavior remain intact. This is internal `DiagnosticOnly` metadata; it does not admit a clock/timing profile or change canonical HWIR.

Files: `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralFunctionBoundary.cs`, `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateEquation.cs`, and `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralTypedStateTargetChecks.cs` plus runner registration.

Commands and results, Core root `C:\Users\Yuriy\Desktop\CircuitWeave-main`:

~~~powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore -- --typed-state-target-only
# exit 0; version 7→8, type/duplicate/overflow refusal checks passed
dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q
# exit 0; 1,020 warnings, 0 errors
~~~

The broad source-linked prototype run exited `0` and emitted passing non-8080 state CFG, multi-target join, ordered transition, and mutation/refusal checks including the new typed target result. Log: `TempEnv/r32-full-prototype-run.log`, 16,791 bytes, SHA-256 `22372A34DB8AB991EB9EE26275A2D00306A22AEC54AE3A52986CA3EB84EB0D34`. This slice is not actual ADC, production general CFG admission, schedule/timing evidence, HWIR or RTL evidence.

## HardwareBridge · capture and fresh-run binding

Verified the independent `CSharpCapture/HardwareBridge.CSharpCapture.csproj` Release build and built `CscLaunchProbe`, its `FixtureCsc`, and `CscLaunchProbe.Tests`. The synthetic fixture harness passed same-run target-input inventory, exact byte snapshot, pre-launch run-binding mismatch refusal, path/hash pin rejection, and no-launch/logging refusal checks. These are observer-harness checks, not mutations of a formed Csc log/receipt or of the Core request-binding engine. The test process exited 0. Commands, HardwareBridge root `C:\Users\Yuriy\Desktop\HybridCPU Compilers\Compilers\HybridCPU_Compiler\HardwareBridge`:

~~~powershell
dotnet build CSharpCapture/HardwareBridge.CSharpCapture.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet build HWIR/EvaluatedProjectGraph/TaskTimeObserver/CscLaunchProbe/CscLaunchProbe.csproj -c Release -v:q
dotnet build HWIR/EvaluatedProjectGraph/TaskTimeObserver/CscLaunchProbe/FixtureCsc/FixtureCsc.csproj -c Release -v:q
dotnet build HWIR/EvaluatedProjectGraph/TaskTimeObserver/CscLaunchProbe/Tests/CscLaunchProbe.Tests.csproj -c Release -v:q
# each exit 0; 0 warnings, 0 errors
$env:CW_CSC_PROBE_EXE = Join-Path $PWD '.artifacts/bin/CscLaunchProbe/net11.0/CscLaunchProbe.exe'
$env:CW_CSC_FIXTURE_EXE = Join-Path $PWD '.artifacts/bin/FixtureCsc/net11.0/FixtureCsc.exe'
dotnet run --project HWIR/EvaluatedProjectGraph/TaskTimeObserver/CscLaunchProbe/Tests/CscLaunchProbe.Tests.csproj -c Release --no-build
# exit 0
~~~

This verifies the synthetic Csc launch and target-input observer. `CoreHlsCaptureEngineV1` separately compiles and its reader checks bind run/build/node identity, child PID and response SHA across the launch log and target receipt; this harness does not execute its request-binding path. Production universal capture host, complete captured compiler inputs and proof that those exact bytes were consumed by a real Csc run remain `NotEstablished`. Qualification remains `DiagnosticOnly/NotAdmitted`; M0-Q `Blocked`, M6-Q/M8-Q `NotRun`.

## Cross-slice status

Core typed scalar/state descriptor: `DiagnosticOnly`. Actual ADC route: `NotEstablished`. Canonical HWIR and RTL for this slice: `NotRun`. Source→RTL: `Unmapped`. HB synthetic same-run target capture: `CandidateOnly`; production capture and Csc consumption: `NotEstablished`. No Studio loader or native UI acceptance was run. WinUI and Golden were not accessed.
