# Implicit static state refusal boundary

This focused U5 negative fixture pins an exact `ulong -> ulong` method symbol from a compiler input snapshot. A same-signature stateless `Echo` control remains `CandidateOnly`; methods that update `static ulong Counter` by assignment or increment, and a method that reads the field, must be refused with the current scalar effect diagnostics. Refused results must have no candidate design or source maps, so they cannot hand off HWIR, RTL, or publication artifacts.

This fixture checks the fail-closed boundary only. It does not lower state, define a clocked state owner, snapshot/commit timing, reset or initialization precedence, state priority, observable tick boundary, or temporal equivalence. Per ADR-0020, it does not close S3/U5 and does not change canonical HWIR v0.1.

Run with the repository-pinned SDK:

```powershell
dotnet restore tests/CircuitWeave.CWINT06.ImplicitStaticStateRefusal/CircuitWeave.CWINT06.ImplicitStaticStateRefusal.csproj
dotnet build tests/CircuitWeave.CWINT06.ImplicitStaticStateRefusal/CircuitWeave.CWINT06.ImplicitStaticStateRefusal.csproj -c Release --no-restore -v:minimal
dotnet run --project tests/CircuitWeave.CWINT06.ImplicitStaticStateRefusal/CircuitWeave.CWINT06.ImplicitStaticStateRefusal.csproj -c Release --no-build
```
