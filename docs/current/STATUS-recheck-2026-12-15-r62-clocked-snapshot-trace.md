# R62 · clocked typed snapshot trace · 2026-12-15

## Revision and toolchain

Core `.git/HEAD` resolves to `refs/heads/master` at `c5b4faca7bf61bd81673c177213b1a4691cd0695`. `git status --short` crashes on this host (process exit `-1073741801`), so the dirty inventory is `EvidenceUnavailable`; this receipt does not assert a clean worktree. SDK pin is `11.0.101` with roll-forward disabled; `dotnet --version` returned `11.0.101`.

## Slice

Added `BehavioralClockedSnapshotTraceChecks`, an internal diagnostic trace over the R60 typed immutable snapshot committer. A separately compiled C# edge function defines `reset ? 0 : enable ? unchecked(current + delta) : current`; each of four cycles either commits exactly one typed `ushort` write with the next version or submits an empty write set and holds value/version. The pre-edge snapshot for each cycle is the prior immutable result.

The matrix spans five boundary initial values, four deltas, all 256 independent four-cycle reset/enable signal patterns, and four cycle observations: 20,480 edge comparisons total. It covers wraparound, reset/enable simultaneous assertion and multi-cycle version advance. A reset-dominates-enable mutation is required to disagree when the computed update is nonzero. Results: 15,360 committed edges and 5,120 held edges. This combines the commit primitive with an independent edge oracle; it does not execute the extracted R61 HWIR graph through the committer, and it does not establish stalls, faults, emitted RTL, or full S3 timing semantics. Status remains `DiagnosticOnly/NotAdmitted`; RTL `NotRun`.

## Verification

SDK `11.0.101`:

```powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj
# exit 0
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore -- --clocked-snapshot-trace-only
# exit 0; cycleOracle=20480; committedEdges=15360; heldEdges=5120; priority mutation detected
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
# exit 0; prior packed CFG/state/helper and generic materializer profiles passed with R62 trace included
```

The full run log is `TempEnv/r62-full-prototype.log`, SHA-256 `8976b88d71506f7a7f6010fe0443ee029ea7ecc1c3a17c31802aa1c84eef3106`.

