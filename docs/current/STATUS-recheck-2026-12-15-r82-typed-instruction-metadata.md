# R82 · typed instruction metadata at the state projection boundary · 2026-12-15

## Scope

R81 added operation signature and conversion metadata validation to the common state projector. R82 closes adjacent gaps for caller-supplied or replay-mutated instructions: constants must carry a value within their declared bit width; nonconstants cannot carry `ConstantBits`; only arguments may carry `ArgumentOrdinal`; and the state boundary refuses ROM payload metadata because ROM reads are outside its accepted contract. The production-assembly fixture mutates a valid constant to `2^width` and observes refusal. Separate mutations also verify refusal of constant bits on `Add`, an argument ordinal on `Add`, ROM words on `Add`, and an invalid conversion kind. Existing valid constant, formal argument, conversion, typed operation, state commit and ordered-event cases remain positive.

This is diagnostic validation of an existing typed boundary. It adds no instruction semantics, memory execution, helper/fault execution, timing, admission, HWIR or RTL behavior.

## Repository and toolchain

- Core checkout: `C:\Users\Yuriy\Desktop\CircuitWeave-main`; `global.json` pins .NET SDK `11.0.101` with roll-forward disabled; `dotnet --version` returned `11.0.101`.
- Core `master` branch ref and final HEAD reflog agree on `c5b4faca7bf61bd81673c177213b1a4691cd0695`.
- `git status --short` exited `-1073741801`; full dirty inventory is `EvidenceUnavailable`.
- `CircuitWeave.Studio.WinUI`, Golden and native GUI were excluded and not accessed.

## Verification

- `dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release -v:q` — exit 0; 0 warnings, 0 errors.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build` — exit 0. Production typed state commit oracle: 10 comparisons; operation-signature and five instruction-metadata mutations refuse; positive commits and existing selector/SSA/order/memory refusal checks pass.
- [PublicFrontend build log](../../TempEnv/r82-publicfrontend-build.log): 152 bytes, SHA-256 `e088bfa78bff53b44c3db2b1f5d8c5e4d9fdefbfa8c6030a00840f17f761ef2b`.
- [PublicFrontend runner log](../../TempEnv/r82-publicfrontend-run.log): 2,342 bytes, SHA-256 `e30c6a62cb0e5749c95d697af285eb7b0c0fa98a52535e44b27c1160a4a94c7b`.
- Projector source SHA-256 `498281f2942798d8ac7d89067758523394d170e86554a3f47e9e341f6356343a`; production-entry fixture SHA-256 `5f1e919b3118f8676051d082ff41acc278e1839db861bc199d0582f9d825be89`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q` — exit 0; 0 warnings, 0 errors.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build` — exit 0; full diagnostic prototype runner passed, including shift/state CFG, memory model, canonical HWIR and synthetic MLIR regressions.
- [Prototype build log](../../TempEnv/r82-bir-build.log): 152 bytes, SHA-256 `3ae51c8b78799eff5b437aa132cac3f4d6a6dac84fc897de971d299d3935d386`.
- [Prototype runner log](../../TempEnv/r82-bir-run.log): 19,376 bytes, SHA-256 `d53e754bc5ad991a2e7b03bc11acd4319efc3ddcdb89468b8ca9f55e2fb1275b`.

## Disposition

The shared state projector now validates operation signatures and the local constant/argument/conversion/ROM metadata invariants it relies on. Evidence remains `DiagnosticOnly/NotAdmitted`; canonical HWIR is not promoted, RTL `NotRun`, Source→RTL `Unmapped`, and native Studio acceptance `NotRun`. Helper/fault execution, bounded loops, memory/alias admission, scheduling and composition remain separate dependencies. HardwareBridge R36 capture evidence remains diagnostic; Csc consumption `NotEstablished`, admission `NotAdmitted`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, and qualification `NotEstablished`.
