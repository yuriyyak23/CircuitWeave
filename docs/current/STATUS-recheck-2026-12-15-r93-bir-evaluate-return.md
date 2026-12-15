# R93 — Typed BIR evaluation separated from snapshot commit

**Date:** 2026-12-15  
**Scope:** diagnostic typed BIR/SSA state-transition evaluation only  
**Disposition:** `DiagnosticOnly/NotAdmitted`

## Change

Split bounded BIR execution from snapshot mutation. `BehavioralStateSnapshotTransitionInterpreter.TryEvaluate` now returns the selected CFG return block and its ordered typed result tuple, exposed through a read-only collection. `TryEvaluateAndCommit` remains the compatibility wrapper and passes the selected tuple to the existing atomic `BehavioralStateSnapshotCommitter.TryCommitReturn` validation and commit path. No binder, projector, schema, reader, canonical HWIR, timing, clock, fault, or admission behavior changed.

The non-8080 `CfgFixture.PairReturns(bool, ushort, byte)` regression checks both return paths against its compiled C# oracle and independent formula. It verifies the returned block belongs to the source CFG's two return sites, result ordinals/types/bits remain ordered, the evaluation result collection is read-only, and the input snapshot's bits and versions remain unchanged. The compatibility wrapper then commits the same tuple atomically to both typed state targets. Existing stale snapshot, malformed-result, missing-selector, duplicate-selector, and wrong-predecessor refusals remain covered.

The first local runner attempt failed in the new assertion because the fixture assumed a fixed ordering for the two source CFG return blocks. The assertion was corrected to validate the selected block against the actual CFG return set while checking the ordered result tuple for each branch; the rebuilt full runner then passed. No production behavior was changed to accommodate that fixture ordering.

## Verification

- SDK: `11.0.101`; `global.json` pins `11.0.101`, `rollForward=disable`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj` — exit `0`; full runner passed, including multi-return CFG (131,072 oracle comparisons) and snapshot/commit compatibility fixtures.
- `dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -c Release` — exit `0`, 1,020 existing XML documentation warnings, 0 errors.
- `dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj` — exit `0`; production-assembly typed BIR return-to-snapshot commit and refusal checks passed.
- Logs and exit files: `TempEnv/r93-bir-evaluate-returns-20261215/`.
- SHA-256: `build.log` `1f35c198c074027b9b99ca779294efbf86be56179996f933f14c971479fb0d74`; `full-runner.log` `4aa82ee3986c5030390757dc5284588b64e83c0d86e9d55fb7164ff26177dbc8`;
  `publicfrontend-build.log` `884602d8798f39f0ec1a3e689df98ecc7031f4329793f9e6589f4046b9c2661b`; `publicfrontend-runner.log` `30fa2246b8a320d2df5807c9ea503dfbfca2a9a175738ee9137e2f3cbbd5d67d`.

## Boundaries and status

This extraction makes evaluation reusable while keeping snapshot commit explicit. It does not define edge timing, reset/enable behavior, helper execution, fault recovery, memory/alias behavior, scheduling, production compiler admission, or a hardware route. ADR-0020 still bounds state/timing behavior; helper/fault semantics remain gated by ADR-0030 owner decisions. ROM remains under ADR-0021 and `GetParity` stays refused. HardwareBridge production universal capture remains `NotAdmitted` under ADR-0028; its fresh-run fixture does not establish Csc input consumption.

Core HEAD and dirty inventory: `EvidenceUnavailable` (`git rev-parse HEAD`, `git status --short`, and `git --version` each exited `-1073741801` in this environment). Qualification remains `M0-Q=Blocked`, `M6-Q/M8-Q=NotRun`, readiness `NotEstablished`; RTL `NotRun`, Source→RTL `Unmapped`, UIv2 loader `NotRun`. Strict readers and `CWHLS1017`/`CWHLS2010` refusal behavior are unchanged. No Studio project was accessed.
