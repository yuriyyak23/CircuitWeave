# CW-INT-06 mixed signed/unsigned comparison

This focused S1 fixture checks C# binary numeric promotion for `long` compared with `uint`. Roslyn must zero-extend the unsigned 32-bit operand to signed `i64`, then perform the selected signed comparison and produce `bool/i1`. Six direct operators are exercised, with an alpha-renamed type/method/parameter set. A separately compiled exact-source C# oracle checks boundary pairs and deterministic full-width samples.

The profile is pure, combinational, has no overflow or fault behavior, and contains no state, memory, time, channels, assertions, or instances. An explicit sign-extension mutant must have different semantics when the `uint` sign bit is set. Changing `<` to `<=` must diverge at equality; an effectful `left++` comparison must refuse.

This is bounded `CandidateOnly` fixture evidence only: source revision is `NotEstablished`; strict admission, canonical HWIR, RTL, and publication are `NotRun`. It does not establish general mixed-width arithmetic support.

Run with the repository-pinned SDK:

```powershell
dotnet restore tests/CircuitWeave.CWINT06.MixedLongUIntComparison/CircuitWeave.CWINT06.MixedLongUIntComparison.csproj
dotnet build tests/CircuitWeave.CWINT06.MixedLongUIntComparison/CircuitWeave.CWINT06.MixedLongUIntComparison.csproj -c Release --no-restore -v:minimal
dotnet run --project tests/CircuitWeave.CWINT06.MixedLongUIntComparison/CircuitWeave.CWINT06.MixedLongUIntComparison.csproj -c Release --no-build
```
