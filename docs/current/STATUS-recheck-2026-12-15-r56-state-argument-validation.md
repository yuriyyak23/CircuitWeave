# R56 · typed state argument validation · 2026-12-15

Core HEAD ref/reflog evidence remains `c5b4faca7bf61bd81673c177213b1a4691cd0695` as recorded in R54. Bundled Git status crashes with exit `-1073741801`, so the complete dirty inventory is `EvidenceUnavailable`. SDK pin is `11.0.101` with `rollForward=disable`.

The diagnostic `BehavioralStateEquation.Bind` now fails closed if a scalar SSA `Argument` is outside the entry block, has operands, or repeats a formal `ArgumentOrdinal`. The focused fixture checks the duplicate-ordinal refusal in both typed-target and compatibility overloads using matching argument types. Existing positive multi-target binding remains intact: reads bind `counter@7` and `mode@12`, and the counter write advances `7→8`.

Commands and results:

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build
# exit 0; full diagnostic runner passed, including typed state target/version and SSA argument refusal checks
```

Disposition remains `DiagnosticOnly/NotAdmitted`. Capture is `NotEstablished`; scheduler selection and canonical HWIR/RTL are `NotRun`. No production admission, public schema, timing, or broader CFG/effect semantics changed. Strict readers remain unchanged.
