# CW-INT-06 generic guarded unsigned word division

This isolated fixture exercises the generic Roslyn path for one exact total function `u64 × u64 → u64`. It truncates both inputs to their low `u32` words, returns `ulong.MaxValue` when the low-word divisor is zero, otherwise computes unsigned `u32` division and applies the source-defined unchecked sign extension `u32 → i32 → i64 → u64`.

The profile is pure, combinational, and fault-free. It has no state, memory, time, channels, assertions, or instances. The independently compiled C# source oracle checks a boundary cross-product and 50,000 deterministic full-width input pairs. Alpha-renaming must preserve the typed graph. A wrong zero fallback must disagree with the oracle; wrong low-word selection, zero guard, zero extension, unguarded division, and effectful forms must refuse without a candidate.

This is bounded `CandidateOnly` fixture evidence only: source revision is `NotEstablished`; strict admission, canonical HWIR, RTL, and publication are `NotRun`. It does not claim general `ulong` division support.

Run with the repository-pinned SDK:

```powershell
dotnet restore tests/CircuitWeave.CWINT06.GuardedUnsignedWordDivide/CircuitWeave.CWINT06.GuardedUnsignedWordDivide.csproj
dotnet build tests/CircuitWeave.CWINT06.GuardedUnsignedWordDivide/CircuitWeave.CWINT06.GuardedUnsignedWordDivide.csproj -c Release --no-restore -v:minimal
dotnet run --project tests/CircuitWeave.CWINT06.GuardedUnsignedWordDivide/CircuitWeave.CWINT06.GuardedUnsignedWordDivide.csproj -c Release --no-build
```
