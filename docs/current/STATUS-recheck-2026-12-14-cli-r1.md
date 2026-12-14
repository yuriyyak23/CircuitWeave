# Core CLI recovery replay R1 — CW-INT-01/R0

Date: 2026-12-14 (Europe/Moscow)

## Revision and toolchain

Core HEAD: `b6040c78300279ca1a3e96d56e6e572499612f63` (unchanged). SDK pin and observed SDK: `11.0.101`; `global.json` SHA-256 `69d9658aa917dc1cdd909d0f192fdc3eb410c501c8ed1d28052db05e7ccd06e4`. The run started with 26 dirty paths; it did not alter tracked project/source files.

## Replay command and result

Command: `& .\eng\build.ps1 -ReceiptOut C:\Users\Yuriy\AppData\Local\Temp\cw-int01-current-head-cli-r1-out-final2`

Exit code: `0`. The generated CW-INT-01/R0 receipt reports `result=Passed`, `mandatoryManaged=Passed`, `conditionalCli=Passed`, `conditionalNative=NotRun`, `documentedNativeNoGo=Blocked`. All ten captured command exit codes are `0`: SDK query, Architecture.Smoke restore/build/run, CLI project-reference preflight, solution restore/build, and P14 CLI restore/build/run. Golden source-integrity checks are `NotRun` because no Golden checkout was provided. Native CIRCT/Verilator/Yosys/FPGA/ASIC acceptance is `NotRun`; the report explicitly disclaims RTL acceptance, independent verification, target observation, and physical signoff.

The R0 runner requires its output directory outside source worktrees. It refused an initial in-repository `TempEnv/current-head-cli-r1-receipt` output with exit `21` and `report output must be outside source worktrees and not a symlink`; this was an invalid output location, not the historical CLI failure. Two later attempts were cancelled before test execution to avoid overlapping the primary behavioral runner. Their console logs are retained under `TempEnv` and are not counted as R0 test results.

Successful receipt package was produced in OS temp at `C:\Users\Yuriy\AppData\Local\Temp\cw-int01-current-head-cli-r1-out-final2`, then copied byte-for-byte to `TempEnv/current-head-cli-r1-receipt` after the run. The two trees' per-file lengths/SHA-256 values were checked equal. The retained package has 13 files, total 1,408,968 bytes. `receipt.v1.json`: 6,246 bytes, SHA-256 `CA7697AB4BD97EF48D176E2C49D1D286A6EF4440E35C934D3417316BFDD510DB`; `receipt.v1.sha256` sidecar declares the matching lowercase digest and is 82 bytes. Final console log `TempEnv/current-head-cli-r1-console-attempt4.log`: 112 bytes, SHA-256 `B1713BBAB9EB02CDE47BA50D6D0ED5DAE62D96CAF7FB814D02212975DC3497A2`.

Interrupted/invalid-attempt logs, retained without reuse:

- `TempEnv/current-head-cli-r1-console.log`: 163 bytes, SHA-256 `544F92B6F187D4BE9535FF962E0126B2E6F86BB457EF1D0E4B1BCDA77D2BAD4F`; in-worktree output refusal, exit `21`.
- `TempEnv/current-head-cli-r1-console-attempt2.log`: 105 bytes, SHA-256 `D584415DBA790A5BC3951F28571B98F766B22B153CF6EB6911DC8C7F00F45718`; interrupted before runner completion.
- `TempEnv/current-head-cli-r1-console-attempt3.log`: 111 bytes, SHA-256 `6DA8F6D3411DEB909A9AC5428555C6AC033FD4B12347401C7437832731DE6A32`; interrupted before runner completion.

## Recovery conclusion

The prior R0 checklist replay at HEAD `5391f6f4b608b69fc4db9f547c461e6f202cc082` and this replay at `b6040c78300279ca1a3e96d56e6e572499612f63` both pass. The historical failure is **NotReproduced** on these baselines. Its root cause remains unknown because its exact failing invocation and original receipt/log are unavailable; request those exact bytes from the Core CLI owner before attempting a fix or claiming closure. This replay is local evidence only and does not establish hosted CI, Golden, RTL, or native acceptance.
