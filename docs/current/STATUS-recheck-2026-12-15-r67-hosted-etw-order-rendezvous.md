# R67 · hosted ETW child identity order rendezvous · 2026-12-15

## Revision and toolchain

Core `.git/HEAD` resolves through `refs/heads/master` to raw commit `c5b4faca7bf61bd81673c177213b1a4691cd0695`. `git rev-parse HEAD` and `git status --short` fail with `-1073741801`; dirty inventory is `EvidenceUnavailable`, and this receipt does not claim a clean tree. `global.json` pins SDK `11.0.101` with roll-forward disabled; `dotnet --version` returned `11.0.101`. `CircuitWeave.Studio.WinUI` was excluded.

## Observer change

`ObserveHostedChildAsync` previously refused `ProcessStart` if the ETW callback arrived before the sandbox host reported the suspended child identity. The same Core smoke already had a bounded, order-independent `HostedChildCorrelation`, but the live hosted observer did not use it. The observer now arms this rendezvous with the current parent PID/key and exact staged executable path before launching the host child. An ETW start can be buffered first; the suspended callback can arrive first; either order admits the child only after PID and creation FILETIME match. Parent PID/key, canonical image path, process key, single-child constraint, host result identity, allowlisted read ranges, and cleanup checks remain required. Duplicate/mismatched starts still refuse.

This changes only the diagnostic smoke observer. It does not launch Csc, prove Csc input byte identity/semantic consumption, or change producer admission. `CscInputConsumption=NotEstablished`; production admission remains `NotAdmitted`, M0-Q remains `Blocked`, and qualification remains `NotEstablished`.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj -c Release
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj -c Release --no-build --no-restore
# exit 0; 70 synthetic reducer/mapping checks, no ETW
dotnet run --project tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj -c Release --no-build --no-restore -- --hosted-host-check
# exit 0; isolated host callback identity, lifecycle and cleanup checks; fake normalized events, no ETW/Csc
```

Live hosted ETW and Csc were not run in this receipt. The previous R64 opt-in ETW attempt refused with `KernelSessionAccessDenied`. The unsafe direct-child observer remains unused.

## Source pins at verification

| File | Bytes | SHA-256 |
|---|---:|---|
| `tests/CircuitWeave.CscFileIoObservation.Smoke/WindowsCscEtwObserver.cs` | 54647 | `6aedbaf78e6e23687ba65673f8cd5a8078605a5783e2cae71cf8022783eff9ba` |
| `tests/CircuitWeave.CscFileIoObservation.Smoke/TraceEventAdapterMapping.cs` | 19217 | `fe3d3b80dfe43477b0b7fcb33a2a98561a02dd23c77efe8c9e1068a4690a5c62` |
| `tests/CircuitWeave.CscFileIoObservation.Smoke/Program.cs` | 45004 | `a5dac14b2545944b8ab8871e5fb4f73261230fbcab21fae887871e34298cb7b0` |

