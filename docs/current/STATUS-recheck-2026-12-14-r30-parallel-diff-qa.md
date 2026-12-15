# Core R30 — QA of parallel typed scheduling/transition changes

Date: 2026-12-14 (Europe/Moscow)

## Scope and revision

Core HEAD during the main QA pass: `e9e483301451b8597fd4521ad3354da12eb7f3fb`; SDK `11.0.101`, `rollForward=disable`. Parallel changes include typed straight-line schedule projection/problem construction, clocked transition composition, memory-region/access analysis, CLI scheduling and clocked SystemVerilog emission. The independent compiler-pipeline checkout was not present among the available workspace repositories; the active related changes were in Core and HardwareBridge.

The implementation and test-only fixes were subsequently committed together at Core `cd328f9f59c578fd307291a6e9bcebf2d13a1adb`; the post-commit worktree was clean at that checkpoint. The final rerun below is on this exact committed HEAD. Later changes are recorded in the R31 follow-up below.

## Checks and test-harness corrections

- Production Roslyn frontend and CLI Release builds passed (0 errors); frontend emitted 1,037 existing XML documentation warnings.
- Sequential-intent smoke passed with 32 assertions; schedule-certificate smoke passed with 21 refusal cases.
- The pinned SSP feasibility script returned exit 1 because the local `circt-opt` SHA did not match the required pin. The pinned Linux/WSL runtime is unavailable here; result is `EvidenceUnavailable`, not a source regression.
- The existing behavioral prototype test graph initially failed to compile because the newly linked files needed Frontend.Abstractions and the source-linked compatibility fixtures referred to removed operation-property names. The test project now references Frontend.Abstractions, excludes the production-only partial frontend routes from its source-link glob, and checks current typed operation properties. Production frontend/CLI builds independently compile those routes.
- Added direct `ScheduleProblemBuilder` checks for a two-operation SSA chain, eight malformed-input refusals and caller-list mutation isolation.
- Existing boundary assertions compared frozen instruction records through reference equality of copied operand collections. They were changed to compare instruction fields and operand sequences. Scalar-profile mux assertions now accept either structural mux nodes or the operation-form `mux` and exercise polarity mutation on both forms. These were stale test assumptions; no functional code was changed by this QA work.

Final post-commit verification on Core `cd328f9f59c578fd307291a6e9bcebf2d13a1adb`:

- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore -v:q` — exit 0, zero warnings/errors; log `TempEnv/qa-cd328-core-build.log`, 152 B, SHA-256 `ED7136A7A4538ED9EA9D471115F65F791365BD7A7674CE0C1172B5148E3FDA88`.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore` — exit 0. The suite completed through synthetic multi-result CFG, source-compiled transition, independent C# oracles, and canonical HWIR checks. Log `TempEnv/qa-cd328-core-run.log`, 16,679 B, SHA-256 `2158EB797A1708845D8C3F797250B89236453A2B367685596D00304E3887D4FE`.
- Current-tree Release builds of `CircuitWeave.Frontend.Roslyn` and `CircuitWeave.Cli` — exit `0/0`, 968 and 3,034 warnings respectively, zero errors.
- Follow-up memory-analysis fixture was added to the same test runner and project now references Frontend.Roslyn. Its first fixture attempt failed because the simple pinned-input constructor supplies only corelib; the test was switched to explicit captured TPA metadata and then corrected to use the canonical array signature `byte[]` (array display format, unlike scalar `System.Byte`). This was test setup, not a production defect.
- Follow-up `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q` — exit 0, zero warnings/errors. The complete matching `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build` — exit 0. Added coverage confirms pinned constant-index read/write order and region versions, plus refusals for dynamic index, array alias, conditional access, and out-of-bounds access. Full run also passed the existing source-derived typed state, CFG, helper, memory oracle, and multi-result checks.
- The targeted test now invokes `AnalyzeMemoryAccesses`; this closes the specific public API fixture gap noted below. `ProjectStraightLineSchedule` and `ExtractClockedTransition` still lack direct runner calls. Clocked smoke exercises hand-built HWIR and only one-register shapes; new multi-register/emitted logic graph branches have no fixture evidence. `CirctSspRunner`/CLI scheduling have no available pinned-runtime acceptance.

## Outstanding coverage

The focused fixture is source-pinned diagnostic coverage only. It does not establish production project capture, memory admission, RTL, or qualification. All compiler admission and qualification claims remain at their prior status.

## R31 follow-up · current Core tree and public entry tests

The current branch tip is `990cedeed40ca7cc86ea9cda6d3d513867da734a`, read from `.git/refs/heads/master` and the final `.git/logs/HEAD` transition. The bundled Git executable crashes in this checkout (`git status`, `git rev-parse`, and `git show` each exit `-1073741801`), so a full dirty-path inventory is unavailable; this follow-up includes known test/project and status-document edits. SDK remains `11.0.101`.

- A direct Release build of Frontend.Roslyn passed with 996 warnings and 0 errors; its log is `C:\TempEnv\core-frontend-current-build.log`, SHA-256 `019FCF6C212FD43ED516C714E5C21EED444A56B5284DA620E6C4B20983E5D0EF`. CLI Release build passed with 3,318 warnings and 0 errors; log `C:\TempEnv\core-cli-transition-build.log`, SHA-256 `115DEBCAF2C261F00C670CB9619A9878E699664C3E7DDDE02C9E3100ECC97A2B`. Independent concurrent builds also passed; warning totals varied between incremental and full builds, and all reported zero errors.
- The source-linked behavioral prototype project was repaired for the new production layout: its glob now excludes partial production entry routes that require the owning frontend `inputs` context or newly evolved packed-state model, and its test-only source link includes the ROM expansion dependency used by its synthetic MLIR helper. Build passed with 0 warnings/errors (152-byte log SHA-256 `04CC1F2C320A0B790AD1392A1D5E043605DC41B5F2E14DD4AC26C727742317DA`); full runner passed, log 16,679 B SHA-256 `3D2713BE9353D5277359F1713FCFE45601D382DBFBAE033705BDFB195B995AC4`.
- Added `tests/CircuitWeave.CWINT06.PublicFrontend.Tests`, a separate public-API runner which references the built Frontend assembly rather than source-linking its partial class. Build passed with 0 warnings/errors (152-byte log SHA-256 `82D180F0DA31EE377736BFF19F3FF67D028A4392A7B8CAA1BEFE5A6477A2A951`); run passed, log SHA-256 `514F2A6DCD1CCA30142CA32AEFB91DD6BB3F6523D7E4E524BD60CD93197E1993`. It directly exercises `AnalyzeMemoryAccesses` ordering and refusal cases, plus `ExtractClockedTransition` missing-contract/no-equation refusals, cancellation, and a source-pinned enabled synchronous-reset register composition.
- Two intermediate fixture failures were corrected without production edits: a conditional CFG refusal preserves `SymbolDigest`, and source analysis reports an out-of-view constant access as `HWMEM0002` before region-version analysis. Both tests now assert the actual public contract. Independent replays agree.

This does not test multi-equation composition, `ProjectStraightLineSchedule`, transition publisher refusal/cancellation retaining a previously accepted publication, RTL emission, or an end-to-end loader route. The new clocked transition path is diagnostic/public-API coverage only; it does not prove producer policy, artifact publication, or hardware equivalence.
