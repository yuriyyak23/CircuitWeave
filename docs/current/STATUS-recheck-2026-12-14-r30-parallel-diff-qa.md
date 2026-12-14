# Core R30 — QA of parallel typed scheduling/transition changes

Date: 2026-12-14 (Europe/Moscow)

## Scope and revision

Core HEAD during the main QA pass: `e9e483301451b8597fd4521ad3354da12eb7f3fb`; SDK `11.0.101`, `rollForward=disable`. Parallel changes include typed straight-line schedule projection/problem construction, clocked transition composition, memory-region/access analysis, CLI scheduling and clocked SystemVerilog emission. The independent compiler-pipeline checkout was not present among the available workspace repositories; the active related changes were in Core and HardwareBridge.

## Checks and test-harness corrections

- Production Roslyn frontend and CLI Release builds passed (0 errors); frontend emitted 1,037 existing XML documentation warnings.
- Sequential-intent smoke passed with 32 assertions; schedule-certificate smoke passed with 21 refusal cases.
- The pinned SSP feasibility script returned exit 1 because the local `circt-opt` SHA did not match the required pin. The pinned Linux/WSL runtime is unavailable here; result is `EvidenceUnavailable`, not a source regression.
- The existing behavioral prototype test graph initially failed to compile because the newly linked files needed Frontend.Abstractions and the source-linked compatibility fixtures referred to removed operation-property names. The test project now references Frontend.Abstractions, excludes the production-only partial frontend routes from its source-link glob, and checks current typed operation properties. Production frontend/CLI builds independently compile those routes.
- Added direct `ScheduleProblemBuilder` checks for a two-operation SSA chain, eight malformed-input refusals and caller-list mutation isolation.
- Existing boundary assertions compared frozen instruction records through reference equality of copied operand collections. They were changed to compare instruction fields and operand sequences. Scalar-profile mux assertions now accept either structural mux nodes or the operation-form `mux` and exercise polarity mutation on both forms. These were stale test assumptions; no functional code was changed by this QA work.

Final verification on the same Core HEAD and in-progress source tree:

- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore -v:q` — exit 0, zero warnings/errors; log `TempEnv/qa-current-core-build.log`, 152 B, SHA-256 `62809FC93CB8BCD2D7F314CDA320E4C679F5AD61E3F7B467A075A304421D0205`.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore` — exit 0. The suite completed through synthetic multi-result CFG, source-compiled transition, independent C# oracles, and canonical HWIR checks. Log `TempEnv/qa-current-core-run.log`, 16,679 B, SHA-256 `81A97FBAE52719E7AED314579036DE55A5DA620B99D72D45124EAD6F2BCD1A62`.
- Current-tree Release builds of `CircuitWeave.Frontend.Roslyn` and `CircuitWeave.Cli` — exit `0/0`, 968 and 3,034 warnings respectively, zero errors.
- `git diff --check` — exit 0; only LF→CRLF working-copy notices.

## Outstanding coverage

No current test runner calls `BoundedRoslynHardwareFrontend.ProjectStraightLineSchedule`, `ExtractClockedTransition`, or `AnalyzeMemoryAccesses`. Clocked smoke exercises hand-built HWIR and only one-register shapes; new multi-register/emitted logic graph branches have no fixture evidence. `CirctSspRunner`/CLI scheduling have no available pinned-runtime acceptance. These remain concrete test gaps, not evidence that the APIs pass end-to-end. All compiler admission and qualification claims remain at their prior status.
