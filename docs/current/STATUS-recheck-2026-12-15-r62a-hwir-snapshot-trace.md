# R62a · extracted HWIR graph to typed snapshot trace · 2026-12-15

## Revision and toolchain

Core `.git/HEAD` resolves to `refs/heads/master` at `c5b4faca7bf61bd81673c177213b1a4691cd0695`. `git status --short` crashes on this host (exit `-1073741801`), so dirty inventory is `EvidenceUnavailable`; this receipt does not assert a clean worktree. SDK pin is `11.0.101` with roll-forward disabled.

## Integrated trace

R62a extends the R62 four-cycle state trace so each cycle reads the pre-edge typed snapshot and evaluates the actual source-extracted R61 `HwRegisterNode.NextValue` graph using the independent bounded HWIR evaluator. That graph result is passed to the internal `BehavioralStateSnapshotCommitter`; reset and enable selection uses the extracted register contract, and an independently compiled C# edge method supplies expected next state. All four-cycle reset/enable patterns, five boundary initial states and four deltas pass 20,480 edge comparisons (15,360 commits and 5,120 holds). Version increments exactly once on reset or enabled edges and holds otherwise.

The test rewires extracted `add` to `sub` and requires disagreement with the independent edge oracle. The separate R61 vectors still check simultaneous reset+enable priority, explicit `ResetDominatesHold`, active-high reset, and `HWI0304` refusal for removed priority policy/wrong reset polarity. The existing PublicFrontend entrypoint executes both checks.

`CircuitWeave.Frontend.Roslyn.csproj` grants `InternalsVisibleTo` only to `CircuitWeave.CWINT06.PublicFrontend.Tests` so that this entrypoint can exercise the internal committer directly. No public API or admission path changed. This still does not execute emitted RTL or establish stalls, faults, transaction IDs, or full S3 timing semantics; disposition remains `DiagnosticOnly/NotAdmitted`, RTL `NotRun`.

## Verification

SDK `11.0.101`:

```powershell
dotnet restore tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj
# exit 0
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-restore
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore
# exit 0; memory analysis, R61 graph/priority and R62a graph-to-commit trace, direct CFG, and schedule entrypoints passed
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
# exit 0; prior packed CFG/state and generic materializer profiles passed
```

Full prototype log: `TempEnv/r62a-full-prototype.log`, SHA-256 `5feb7cad1a52854c7b9c0e9d9fefd4be8880e258ee80c384b86b22845e3bc556`.
