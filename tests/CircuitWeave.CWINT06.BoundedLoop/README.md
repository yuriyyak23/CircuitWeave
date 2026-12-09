# CWINT06 bounded static loop and recurrence smoke

This focused runner rechecks the S2 finite-loop profiles independently of the monolithic `CWINT06.BoundedRoslyn` runner. It covers the one-accumulator recurrence and the ascending two-local byte recurrence `acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc));`; the second update consumes the just-updated `acc`. Literal bounds 0, 1, and 16 are compared against an independently compiled C# oracle over all byte input pairs. HWIR mutations check scalar initialization/step/iteration count and both recurrence updates. Refusals cover N=17, runtime bounds, `while`, `break`, reordered assignments, a third local, a wrong target, an extra statement, checked arithmetic, faulting arithmetic, and effects.

The source is embedded in this fixture and byte-pinned by the runner. Its repository revision is `NotEstablished`; results stay `CandidateOnly`. The runner validates prototype semantics and round-trips the existing prototype candidate payload byte-for-byte. Strict canonical HWIR v0.1, publication, and RTL remain `NotRun` because no approved commit identity for this embedded source is supplied.

Run with the repo's restored dependencies:

```powershell
dotnet run --no-restore --project tests/CircuitWeave.CWINT06.BoundedLoop/CircuitWeave.CWINT06.BoundedLoop.csproj
```
