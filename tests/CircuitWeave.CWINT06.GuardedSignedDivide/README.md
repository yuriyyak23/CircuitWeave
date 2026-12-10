# CW-INT-06 generic guarded signed division

This isolated `CandidateOnly` semantic fixture exercises the generic Roslyn frontend's method-name-independent, pure scalar profile for a total `(int32, int32) -> int32` function with explicit guards.

## Semantic contract

- Both inputs and the result are C# `int` / signed 32-bit values.
- If `divisor == 0`, return the declared zero-divisor fallback (`123`).
- If `dividend == int.MinValue && divisor == -1`, return the declared overflow fallback (`-456`).
- Otherwise compute C# signed integer division, which truncates toward zero.
- The body is combinational and has no state, memory, time, channels, assertions, or other effects.
- Lowering uses the existing `divw32_trunc0` operation over the operands' 32-bit bit patterns, then restores signed interpretation. That total operation returns all ones for a zero divisor and wraps `int.MinValue / -1`; the enclosing source guards select their explicit fallback values on both cases, so those internal total-operation values are unobservable. The verifier and CIRCT emitter preserve that total opcode contract.

The paired methods `QuotientAlpha` and `QuotientBeta` differ only in method and parameter names. Their normalized typed graphs must match. A separately compiled C# delegate is the oracle for edge cases and 50,000 deterministic input pairs. Separate fallback mutations must disagree with that oracle at the corresponding edge. Unguarded division and a guard with the wrong predicate must be refused without a candidate design.

This fixture does not establish source provenance, strict admission, canonical HWIR, RTL, publication, or Studio loading. Its result remains `CandidateOnly`; `sourceRevision=NotEstablished`.

Run with the repository's pinned SDK:

```powershell
dotnet build tests/CircuitWeave.CWINT06.GuardedSignedDivide/CircuitWeave.CWINT06.GuardedSignedDivide.csproj -c Release
dotnet run --project tests/CircuitWeave.CWINT06.GuardedSignedDivide/CircuitWeave.CWINT06.GuardedSignedDivide.csproj -c Release --no-build
```
