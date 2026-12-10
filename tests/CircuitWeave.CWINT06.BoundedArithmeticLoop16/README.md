# Bounded unsigned arithmetic loop candidate

This focused S2 fixture checks one exact `uint -> uint` loop: for 16 literal iterations, accumulate `input * (uint)(i + 1)` with unchecked `uint` multiplication and addition. The induction variable and `i + 1` expression are signed `int` (the latter stays in 1..16), then the explicit cast converts that factor to `uint`. Multiplication and accumulation use unchecked unsigned 32-bit semantics and wrap modulo 2^32. The lowered graph must retain unsigned u32 ports and wrap semantics, with no state, memory, fault, time, or effect nodes.

An independently compiled C# source oracle checks boundary inputs and 50,000 deterministic full-width values. A type/method/parameter-renamed implementation must produce the same normalized graph. Changed arithmetic or loop offset must be detected; checked arithmetic, a 17-iteration bound, a runtime bound, and an effectful update must refuse.

The result is bounded `CandidateOnly` fixture evidence only: source revision `NotEstablished`; strict admission, canonical HWIR, RTL, and publication `NotRun`. It does not claim general loop or arithmetic-loop support.

Run with the repository-pinned SDK:

```powershell
dotnet restore tests/CircuitWeave.CWINT06.BoundedArithmeticLoop16/CircuitWeave.CWINT06.BoundedArithmeticLoop16.csproj
dotnet build tests/CircuitWeave.CWINT06.BoundedArithmeticLoop16/CircuitWeave.CWINT06.BoundedArithmeticLoop16.csproj -c Release --no-restore -v:minimal
dotnet run --project tests/CircuitWeave.CWINT06.BoundedArithmeticLoop16/CircuitWeave.CWINT06.BoundedArithmeticLoop16.csproj -c Release --no-build
```
