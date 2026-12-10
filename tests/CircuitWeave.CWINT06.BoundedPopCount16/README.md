# Bounded `ushort` popcount candidate

This standalone runner extends the bounded static-loop semantic profile to one exact unsigned `u16 -> u16` method with a literal 16-iteration loop. C# promotes the shift and mask expression to signed `i32`; the accumulator is unsigned `u16` and each update is unchecked, narrowed modulo 2^16. The admitted profile is pure combinational and has no state, memory, fault, or temporal effects.

The runner compares all 65,536 inputs to a separately compiled `System.Numerics.BitOperations.PopCount` oracle, checks zero, all-ones and all 16 one-hot inputs, and detects shift-direction, mask and off-by-one mutations. It refuses a 17-iteration loop, a runtime loop bound, and an effectful update. Candidate payload serialization is byte-round-tripped, and strict canonical validation must continue to refuse because source revision is not established.

This is bounded fixture evidence only: `CandidateOnly`, source revision `NotEstablished`, strict admission and canonical HWIR/RTL `NotRun`. It does not claim general loop or popcount support.

Run with the repository-pinned SDK:

```powershell
dotnet run --project tests/CircuitWeave.CWINT06.BoundedPopCount16/CircuitWeave.CWINT06.BoundedPopCount16.csproj -c Release
```
