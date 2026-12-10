# CWINT06 bounded static loop and recurrence smoke

This focused runner rechecks the S2 finite-loop profiles independently of the monolithic `CWINT06.BoundedRoslyn` runner. It covers the one-accumulator recurrence and the ascending two-local byte recurrence `acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc));`; the second update consumes the just-updated `acc`. Literal bounds 0, 1, and 16 are compared against an independently compiled C# oracle over all byte input pairs.

The post-loop expression slice returns a pure scalar expression over exactly the final two recurrence locals. Byte candidates cover ascending and descending loops at N=0/1 and match independent C# oracles over all 262,144 ordered byte pairs; Boolean candidates cover both directions at N=0/1/16 and all 24 Boolean pairs. An HWIR operand-order mutation and a Boolean equality mutation must diverge. Parameter, third-local, outer induction-local, checked narrowing, faulting division, effectful expression, and byte N=16 expression candidates refuse; byte N=16 must retain `HWR0610`, while Boolean N=16 is admitted. Every positive candidate passes CandidateOnly prototype validation and byte-exact prototype-payload round-trip. Refusals for the base loop profiles also cover N=17, runtime bounds, `while`, `break`, reordered assignments, a third local, a wrong target, an extra statement, checked arithmetic, faulting arithmetic, and effects.

The focused S2 popcount profile is `PopCount8(byte) -> byte`: an unsigned u8 input and u8 result, initialized u8 accumulator, literal loop bound 8, i32 C# shift/mask operations, and unchecked modulo-256 accumulator update. The candidate must expose eight i32 shift/mask/truncate recurrence steps and has no state, timing, or effect semantics. All 256 byte values are checked against a separately compiled `System.Numerics.BitOperations.PopCount` oracle, including zero, all-ones, and every one-hot byte. Shift-direction, mask, and loop-bound mutations must diverge; 17 iterations, a runtime bound, and an effectful update must refuse. This remains `CandidateOnly`; it does not add general popcount/loop support or establish strict HWIR/RTL.

The source is embedded in this fixture and byte-pinned by the runner. Its repository revision is `NotEstablished`; results stay `CandidateOnly`. The runner validates prototype semantics and round-trips the existing prototype candidate payload byte-for-byte. Strict canonical HWIR v0.1, publication, and RTL remain `NotRun` because no approved commit identity for this embedded source is supplied.

Run with the repo's restored dependencies:

```powershell
dotnet run --no-restore --project tests/CircuitWeave.CWINT06.BoundedLoop/CircuitWeave.CWINT06.BoundedLoop.csproj
```
