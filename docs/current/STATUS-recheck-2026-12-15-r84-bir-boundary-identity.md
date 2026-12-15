# R84 · BIR function identity format at the state projection boundary · 2026-12-15

## Scope

`BehavioralStateTransitionEventProjector.Project` now rejects an empty/whitespace exact method symbol and requires `SemanticTextSha256` to be exactly 64 lowercase hexadecimal characters. The production-assembly fixture exercises empty and whitespace symbols, a short digest, uppercase hex, and non-hex characters. Existing positive state commits continue to pass.

This establishes only identity field presence/format. A syntactically valid but stale digest, false symbol claim, source snapshot mismatch, exact compiler input, or same-run Csc consumption is not detectable here and is not claimed.

## Repository and toolchain

- Core checkout: `C:\Users\Yuriy\Desktop\CircuitWeave-main`; `global.json` pins .NET SDK `11.0.101` with roll-forward disabled; `dotnet --version` returned `11.0.101`.
- Core `master` branch ref and final HEAD reflog agree on `c5b4faca7bf61bd81673c177213b1a4691cd0695`.
- `git status --short` exited `-1073741801`; full dirty inventory is `EvidenceUnavailable`.
- `CircuitWeave.Studio.WinUI`, Golden and native GUI were excluded and not accessed.

## Verification

- `dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release -v:q` — exit 0; 1,020 warnings, 0 errors.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build` — exit 0. Production typed state commit oracle: 10 comparisons; empty/whitespace symbols and three malformed digest forms refuse; existing metadata, origin and typed operation mutations refuse; positive commits pass.
- [PublicFrontend build log](../../TempEnv/r84-publicfrontend-build.log): 865,071 bytes, SHA-256 `bbb6558675985a0b973b91d484ef46bcadf44405afa94c2565a81cdd8375e07a`.
- [PublicFrontend runner log](../../TempEnv/r84-publicfrontend-run.log): 2,422 bytes, SHA-256 `235e2caf00eea3ca5c7ffe5586ac5574ebc983221773edbdb7261ab9949b56c6`.
- Projector source SHA-256 `d734705eb9e82ec36c7552fdceac9c88efae3711ff86dad83878aaff4cc2cfcc`; production-entry fixture SHA-256 `1e0823812d09bd7d3aeecec206e97731a5223a4c690348f62830e78a5dae9052`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q` — exit 0; 0 warnings, 0 errors.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build` — exit 0; full diagnostic runner passed, including state/helper fixtures, memory-model regressions, canonical HWIR and synthetic MLIR cases.
- [Prototype build log](../../TempEnv/r84-bir-build.log): 152 bytes, SHA-256 `d0cf3fddb4193c59c76b4c4d9f84ee3c983c97f5dc73cf2d2dfe660dde0cbad0`.
- [Prototype runner log](../../TempEnv/r84-bir-run.log): 19,376 bytes, SHA-256 `af26fddee275a19a25416dbb0f709dfdce03e5786670446a0997e70eab179ddf`.

## Disposition

This is diagnostic validation of BIR boundary identity formatting only: no signature authenticity or source-lineage claim is made. State projection remains `DiagnosticOnly/NotAdmitted`; HWIR is not promoted, RTL `NotRun`, Source→RTL `Unmapped`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall qualification `NotEstablished`.
