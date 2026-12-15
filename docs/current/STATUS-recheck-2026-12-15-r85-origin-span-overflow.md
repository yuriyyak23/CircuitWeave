# R85 · BIR source-origin span overflow refusal · 2026-12-15

## Change

The common typed state-transition projector now refuses caller-supplied instruction origins when `Start + Length` would overflow `Int32`, in addition to the R83 null-origin/path and negative-span checks. The production-assembly mutation sets `Start=int.MaxValue, Length=1` and verifies refusal. This validates span arithmetic shape only; it does not bind the origin to source bytes, a Roslyn syntax tree, or a compiler run. Empty paths remain accepted for in-memory Roslyn fixtures.

## Inputs and verification

Core is pinned to .NET SDK `11.0.101` (`global.json`, roll-forward disabled). `dotnet restore tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --locked-mode` exited 0. After the overflow mutation was added, the final focused Release build and production-entry runner were:

```powershell
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-restore -v:q
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore
```

Both exited 0; build had 0 warnings and 0 errors. Positive compiled-C# snapshot commits and existing refusal mutations passed, including `overflowingOriginSpan`. The full `BehavioralMultiResultPrototype` locked restore, Release build and run also exited `0/0/0`; build had 0 warnings and 0 errors. Non-8080 ordered state, CFG/SSA, helper/fault, memory-diagnostic and independent oracle checks passed. These remain diagnostic results; production state admission, general CFG, memory admission, cycle timing and RTL are not established by these runs.

Core working HEAD remains the observed `c5b4faca7bf61bd81673c177213b1a4691cd0695` from R84. `git status --short` continues to fail with `-1073741801`, so the dirty inventory is `EvidenceUnavailable`; this receipt does not claim a clean tree. Golden and Studio WinUI were not accessed.

## Pinned logs and source

- Final PublicFrontend build: `TempEnv/r85-core-validation-20261215/publicfrontend-final-build.log`, 152 B, SHA-256 `034dc9dd2ef1d3e71e10a8bf434244714f2318ad45d7aea5675800759ffef54f`.
- Final PublicFrontend run: `TempEnv/r85-core-validation-20261215/publicfrontend-final-run.log`, 2,444 B, SHA-256 `30fa2246b8a320d2df5807c9ea503dfbfca2a9a175738ee9137e2f3cbbd5d67d`.
- PublicFrontend exits: `TempEnv/r85-core-validation-20261215/publicfrontend-final-exit.txt`, SHA-256 `91959263e330609d74bc941287456b75d987f4e061714d24063509f1c1af864f`.
- Full BIR prototype build: `TempEnv/r85-core-validation-20261215/bir-build.log`, 1,456 B, SHA-256 `9c7c77d29f68ae699c11405b5633ec6f9befab85ad2ef3bdff49fe612309799b`.
- Full BIR prototype run: `TempEnv/r85-core-validation-20261215/bir-run.log`, 19,376 B, SHA-256 `276432f47f97ffdc177cf4fe2a7e21bd21132bd498f0d5764ee65290bdcd7067`.
- Six Core phase exits: `TempEnv/r85-core-validation-20261215/exit-codes.txt`, SHA-256 `82f272524901765f92b44db58a578f61e2121d8dd9deeee8a7074098bc21fe2a`.
- Projector source SHA-256 `6f37c90f4fa9171cbb5a57d753e1ace46d31f1c5b0aeefd54fd716c68075f966`; fixture SHA-256 `2c4d37aba68a6bb8492f44beb9aadb68d88efaee0bc9805754b57602844d172d`.

## Disposition

`DiagnosticOnly/NotAdmitted`. The supported helper/fault behavior continues to use its explicit bounded diagnostic contracts; this R85 change adds no helper/fault semantics. Universal capture remains diagnostic: the parallel HardwareBridge recheck passed the existing two-run pinned-Csc/fresh-binding fixture, while actual Csc consumption remains `NotEstablished`, production admission `NotAdmitted`, and M0-Q `Blocked`.

HardwareBridge used SDK `11.0.101`; its [R25 fresh-run recheck log](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/TempEnv/r25-fresh-run-recheck-20261215/run.log) is 1,530 B / SHA-256 `716efcfd39f2fea426c474127c80b20ab7f711c821cc786d13227e419e467824`; [build log](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/TempEnv/r25-fresh-run-recheck-20261215/build.log) is 152 B / `87cc2efb69fb753e3018f577340f53c21cb304e176fff52f3439db3533d1f234`; [exit record](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/TempEnv/r25-fresh-run-recheck-20261215/exit-codes.txt) is 30 B / `804b44ceb5c84c72b9d6c5c7d5aed1550ae136a13cd7ea26d41c11f9fded95a5`. Restore/build/runner exits were `0/0/0`; quiet restore emitted no log bytes.
