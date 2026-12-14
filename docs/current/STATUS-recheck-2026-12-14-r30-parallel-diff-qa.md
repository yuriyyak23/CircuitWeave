# Core R30 — QA of parallel typed scheduling/transition changes

Date: 2026-12-14 (Europe/Moscow)

## Scope and revision

Core HEAD during the main QA pass: `e9e483301451b8597fd4521ad3354da12eb7f3fb`; SDK `11.0.101`, `rollForward=disable`. Parallel changes include typed straight-line schedule projection/problem construction, clocked transition composition, memory-region/access analysis, CLI scheduling and clocked SystemVerilog emission. The independent compiler-pipeline checkout was not present among the available workspace repositories; the active related changes were in Core and HardwareBridge.

The implementation and test-only fixes were subsequently committed together at Core `cd328f9f59c578fd307291a6e9bcebf2d13a1adb`; the worktree is clean. The final rerun below is on this exact committed HEAD.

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

The focused fixture is source-pinned diagnostic coverage only. It does not establish production project capture, memory admission, RTL, or qualification. `ProjectStraightLineSchedule` and `ExtractClockedTransition` still lack direct runner calls. All compiler admission and qualification claims remain at their prior status.
