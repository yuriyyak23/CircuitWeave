# R66 · production Frontend typed BIR snapshot commit entry · 2026-12-15

## Revision and toolchain

Core `.git/HEAD` resolves through `refs/heads/master` to raw commit `c5b4faca7bf61bd81673c177213b1a4691cd0695`. `git rev-parse HEAD` and `git status --short` fail with `-1073741801`; dirty inventory is `EvidenceUnavailable`, and this receipt does not claim a clean tree. `global.json` pins SDK `11.0.101` with roll-forward disabled; `dotnet --version` returned `11.0.101`. `CircuitWeave.Studio.WinUI` was excluded.

## Production-assembly boundary verification

The R64/R65 prototype compiles linked behavioral sources into its own assembly. To verify the actual production assembly, `TypedStateSnapshotCommitEntryChecks` runs in `CircuitWeave.CWINT06.PublicFrontend.Tests`, which references the built `CircuitWeave.Frontend.Roslyn` project and uses the existing narrowly scoped `InternalsVisibleTo` entry. It invokes the production assembly's common Roslyn BIR builder, typed state binder, event projector, and `BehavioralStateSnapshotCommitter.TryCommitReturn` against one bounded non-8080, two-target CFG.

Ten boundary `ushort`/branch cases match a compiled C# delegate and an independent formula, and commit `count@20→21` plus `mix@40→41` atomically while preserving the immutable input snapshot. Refusals cover reordered result descriptors, duplicate block IDs, stale read/write versions, non-return block, incomplete results, duplicate result ordinal, and a `byte` result value of 256. The generated workflow already includes this PublicFrontend project in its `public-frontend-entrypoints` job; hosted CI itself has not run in this receipt.

This verifies the internal diagnostic adapter in the actual production Frontend assembly. It does not execute a common BIR SSA interpreter to supply the result values and does not establish helper/fault execution, clocks/timing, production admission, canonical HWIR, RTL or qualification.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; 0 warnings, 0 errors on this incremental build
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore
# exit 0; public entrypoint checks and ProductionAssembly typed snapshot commit marker passed
```

The full linked-source `BehavioralMultiResultPrototype` build and runner also passed at R65 (`0/0`, 0 warnings/errors) with 64 CFG snapshot commits and ordering/duplicate-block refusals. The production Frontend project compiled as part of the R66 PublicFrontend build.

## Source pins at verification

| File | Bytes | SHA-256 |
|---|---:|---|
| `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/TypedStateSnapshotCommitEntryChecks.cs` | 8698 | `d9a38d7a4cb976a6f6c316748c050df06f951c8620591eb5184beca29540d8a0` |
| `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Program.cs` | 248 | `dcb64e54f36f289210fa787b601eb20619e204720bcac5463ec1203603bde487` |
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotCommitter.cs` | 7747 | `300653cfe5417ddae7611902851a7011e48701cffb14e406f294b73ec7bcf94f` |
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateTransitionEventProjector.cs` | 13853 | `0c5ed77a5edcac4e1ecdca887dff87e129af6d26a02e74ac0d5d06130d73177f` |

