# R68 · hosted process-stop identity binding · 2026-12-15

## Revision and toolchain

Core `.git/HEAD` resolves through `refs/heads/master` to raw commit `c5b4faca7bf61bd81673c177213b1a4691cd0695`. `git rev-parse HEAD` and `git status --short` fail with `-1073741801`; dirty inventory is `EvidenceUnavailable`, and this receipt does not claim a clean tree. `global.json` pins SDK `11.0.101` with roll-forward disabled; `dotnet --version` returned `11.0.101`. `CircuitWeave.Studio.WinUI` was excluded.

## Observer change

The R67 hosted observer bound `ProcessStart` to the suspended-child callback, but on `ProcessStop` it checked only child PID and process key. Added pure `TryMapProcessStop`, which requires the bound child PID/key, expected parent PID and exact staged executable path before producing `ProcessStopped`. The parent process key passed by the event reader is pinned capture context, not independent evidence in the stop payload; this check does not claim otherwise. A mismatch refuses with `CscProcessStopIdentityMismatch`.

This changes only the diagnostic smoke observer. It does not launch Csc, prove Csc input byte identity/semantic consumption, or change producer admission. `CscInputConsumption=NotEstablished`; production admission remains `NotAdmitted`, M0-Q remains `Blocked`, and qualification remains `NotEstablished`.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj -c Release
# exit 0; 0 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj -c Release
# exit 0; 75 synthetic reducer/mapping checks, no ETW
dotnet run --no-build --project tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj -c Release -- --hosted-host-check
# exit 0; isolated host callback identity, lifecycle and cleanup checks; fake normalized events, no ETW/Csc
```

Live hosted ETW and Csc were not run. `CscInputConsumption=NotEstablished`; M0-Q remains `Blocked`.

## Source pins at verification

| File | Bytes | SHA-256 |
|---|---:|---|
| `tests/CircuitWeave.CscFileIoObservation.Smoke/TraceEventAdapterMapping.cs` | 20143 | `4f9dc2116036faf00ddeb0bbdbb29292b54f28452398a90a79aff9e0417ca66f2` |
| `tests/CircuitWeave.CscFileIoObservation.Smoke/WindowsCscEtwObserver.cs` | 54775 | `f1f0674772dbcfcb6c3fd97372c2a0b199949dbe3f23be5bf1231badef496b2c` |
| `tests/CircuitWeave.CscFileIoObservation.Smoke/Program.cs` | 46516 | `46feea52443728157773da63315722de4ac7a4da8f6439305a5abc451c61cec6` |
