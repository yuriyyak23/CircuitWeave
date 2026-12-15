# R55 · typed state formal-binding ambiguity · 2026-12-15

Core HEAD ref/reflog evidence remains `c5b4faca7bf61bd81673c177213b1a4691cd0695` as recorded in R54. Bundled Git status crashes with exit `-1073741801`, so the complete dirty inventory is `EvidenceUnavailable`. SDK pin is `11.0.101` with `rollForward=disable`.

`BehavioralStateEquation.Bind` now fails closed when more than one formal parameter name binds to the same explicitly declared state target. The check applies to both the typed-target and compatibility overloads. The focused fixture verifies refusals for both overloads while preserving the positive multi-target case: reads bind `counter@7` and `mode@12`, and the counter write advances `7→8`.

Commands and results:

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build
# exit 0; diagnostic runner passed, including typed state target/version and duplicate formal-binding refusals
```

Disposition remains `DiagnosticOnly/NotAdmitted`. This contract check does not establish capture or production state/effect admission. Scheduler selection and canonical HWIR/RTL are `NotRun`; timing and broader transition semantics remain gated. No strict reader or wire schema changed.
