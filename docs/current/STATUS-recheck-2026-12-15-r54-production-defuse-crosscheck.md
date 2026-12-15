# R54 · production straight-line typed SSA def-use cross-check · 2026-12-15

Core revision evidence: raw `refs/heads/master` is `c5b4faca7bf61bd81673c177213b1a4691cd0695`; the final HEAD reflog entry agrees. Git status exits `-1073741801`, so the full dirty inventory is `EvidenceUnavailable`. SDK pin is `11.0.101` (`rollForward=disable`). No WinUI or Golden files were accessed.

The production `BoundedRoslynHardwareFrontend.ProjectStraightLineSchedule` path now calls `BehavioralScalarDefUseProjector.Project` after admitted BIR has passed its existing structural/type checks. It maps derived SSA producer/consumer edges to schedule operation IDs and compares them, in order, against dependencies implied by the alias-resolved operation operands. A disagreement refuses the projection. The helper treats arguments/constants as external inputs and resolves transparent aliases. Existing strict BIR admission and multi-block refusal remain in place.

On SDK `11.0.101`, `dotnet restore tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -v:q` exited `0`; the Release build exited `0` with 1,020 warnings and zero errors; the runner exited `0`. It exercised the positive two-operation SSA projection and retained refusal of the multi-block CFG. The workflow includes this project, but hosted CI has not run.

Disposition remains `DiagnosticOnly`; production admission `NotAdmitted`, scheduler selection `NotRun`, canonical HWIR/RTL `NotRun`. This is a dependency cross-check inside the admitted one-block scheduling projection; it does not add CFG, effects, timing, or scheduler behavior. See [R53 scalar Select receipt](STATUS-recheck-2026-12-15-r53-select-def-use.md) for the held-out compiled-C# oracle and full prototype-run results.
