# R83 · BIR source-origin metadata at the state projection boundary · 2026-12-15

## Scope

The shared state projector now rejects caller-supplied instructions with a null origin, null path, negative source start, or negative source length before producing transition events. This prevents a malformed typed BIR boundary from escaping through a projector that did not itself consume the source origin. The production-assembly fixture verifies all four refusal mutations alongside valid origin-bearing state commits.

This check validates only local origin metadata shape. It does not prove that the path/span belongs to the source snapshot, compiler input, signed source→RTL endpoint, or same Csc run. Source→RTL remains `Unmapped` without applicable signed v3 evidence.

## Repository and toolchain

- Core checkout: `C:\Users\Yuriy\Desktop\CircuitWeave-main`; `global.json` pins .NET SDK `11.0.101` with roll-forward disabled; `dotnet --version` returned `11.0.101`.
- Core `master` branch ref and final HEAD reflog agree on `c5b4faca7bf61bd81673c177213b1a4691cd0695`.
- `git status --short` exited `-1073741801`; full dirty inventory is `EvidenceUnavailable`.
- `CircuitWeave.Studio.WinUI`, Golden and native GUI were excluded and not accessed.

## Verification

- `dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release -v:q` — exit 0; 1,020 warnings, 0 errors.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build` — exit 0. Production typed state commit oracle: 10 comparisons; null origin, null path, and negative start/length mutations refuse; positive commits and existing refusal cases pass.
- [PublicFrontend build log](../../TempEnv/r83-publicfrontend-build.log): 865,071 bytes, SHA-256 `d8bee99be7baf3de5acd1e055b1368b2504203317666913ae1c0516dd4b38c9d`.
- [PublicFrontend runner log](../../TempEnv/r83-publicfrontend-run.log): 2,387 bytes, SHA-256 `d3123bd6640548b45a2e7fe16579f6124fe70da8a40c06fe480d4f70db9cd6d0`.
- Projector source SHA-256 `310f044d19f04311379802a1c291a9a6ea67431233ad79e5f478404448a191a6`; production-entry fixture SHA-256 `5acc3817658dd377b71560bc611955bc08cc6601b3ce9fb0eac7eef77f6b7369`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q` — exit 0; 0 warnings, 0 errors.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build` — exit 0; full diagnostic runner passed, including state/CFG and existing memory model regressions.
- [Prototype build log](../../TempEnv/r83-bir-build.log): 152 bytes, SHA-256 `078996206ed0dfc6074121bad5eafe788de8409ba757a110393e051d550ba36a`.
- [Prototype runner log](../../TempEnv/r83-bir-run.log): 19,376 bytes, SHA-256 `7c00268d1770b866c322d577063f4b7eadb207d404959fa4f3faea99e5af8acc`.

## Disposition

The state projection boundary now refuses malformed source-origin metadata. This is diagnostic validation only; it establishes no source identity, compiler consumption, Source→RTL mapping, HWIR/RTL, or admission. `DiagnosticOnly/NotAdmitted`, RTL `NotRun`, Source→RTL `Unmapped`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall qualification `NotEstablished`.
