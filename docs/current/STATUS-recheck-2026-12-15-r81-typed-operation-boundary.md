# R81 · typed operation signatures at the state projection boundary · 2026-12-15

## Scope

The common ordered state projector consumed already-typed BIR and validated SSA availability, but its own boundary did not recheck opcode operand/result signatures. A caller-supplied or replay-mutated boundary could therefore produce state events for an operation that contradicted its declared scalar types. R81 adds a fail-closed signature check against `BehavioralScalarOperationRules` for every instruction and verifies conversion metadata against the actual source and destination types. This duplicates the necessary invariant at the shared state boundary; it does not add operations, helper execution, fault semantics, timing, memory support, or admission.

The PublicFrontend production-assembly fixture now mutates a valid typed `Add` operation into `Equal` while retaining the non-Boolean result type. The common projector refuses the mutation. Existing non-8080 compiled-C# state commits, path/SSA checks, ordered read/compute/write checks, and refusal mutations remain passing.

## Repository and toolchain

- Core checkout: `C:\Users\Yuriy\Desktop\CircuitWeave-main`.
- `global.json` pins .NET SDK `11.0.101` with roll-forward disabled; `dotnet --version` returned `11.0.101`.
- The Core `master` branch ref and final HEAD reflog agree on `c5b4faca7bf61bd81673c177213b1a4691cd0695`. `git rev-parse --verify HEAD` and `git status --short` both exited `-1073741801`; dirty inventory is `EvidenceUnavailable`.
- The desktop instruction excluding `CircuitWeave.Studio.WinUI` was followed; the project was not read, built, tested, or launched.

## Verification

- `dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release -v:q` — exit 0; 2,054 existing warnings, 0 errors.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build` — exit 0. Production typed state commit oracle: 10 comparisons; signature mutation refused; existing positive state commit and selector/SSA/order/memory refusal checks passed.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q` — exit 0; 0 warnings, 0 errors.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build` — exit 0; full diagnostic runner passed, including the 917,504-case shift transition oracle, state/CFG and materializer regressions.
- Logs: [prototype build](../../TempEnv/r81-bir-build.log), 152 bytes, SHA-256 `c692ccb00ac8610050c76e7ac011000e3516d806363f42ea5ad83fdc4884e54d`; [prototype runner](../../TempEnv/r81-bir-run.log), 19,376 bytes, SHA-256 `ab9fb818b947050023564098ca79ac41c05c489b96261b620a4b900e577acd1`.
- Projector source SHA-256 `71fb7f9add536ace1479d94e4413ddcac8cab5111588a7d2ce51aa4696d5cba5`; PublicFrontend fixture SHA-256 `927a085a840df72b7cc3db96c75a66efc1c52664f01c6dc9915323135d371a3e`.

## Disposition

The typed operation signature is now rechecked at the shared state projection boundary. Evidence remains `DiagnosticOnly/NotAdmitted`; canonical HWIR is not promoted, RTL `NotRun`, Source→RTL `Unmapped`, and native Studio acceptance `NotRun`. Helper/fault execution, bounded loops, memory/alias admission, scheduling, and composition remain separate dependencies. Universal capture/fresh-run evidence is tracked in the HardwareBridge R36 record; Csc consumption remains `NotEstablished`, admission `NotAdmitted`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, and qualification `NotEstablished`.
