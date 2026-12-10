# CW-INT-06 signed Int32 comparisons

This focused S1 fixture checks direct scalar comparison results through the generic Roslyn path. It binds exact owned symbols for `<`, `<=`, `>`, `>=`, `==`, and `!=` with signed `int32` operands and a one-bit Boolean result. The alpha-renamed `Before` method in a different type must normalize to the same typed graph as `Less`.

The profile is pure, combinational, and effect-free: signed `i32 × i32 → bool/i1`; comparisons have no overflow and no fault behavior. Positive graphs are CandidateOnly and round-trip through the versioned prototype candidate payload codec byte-for-byte. An independent, separately compiled C# oracle covers a 5×5 boundary matrix and 50,000 deterministic operand pairs per comparison. The `<` to `<=` source mutation must disagree at equal operands; an effectful `left++` comparison must be refused.

This fixture does not establish source revision, strict HWIR admission, RTL, or publication.

Run with SDK `11.0.101`:

```powershell
dotnet build tests\CircuitWeave.CWINT06.SignedInt32Comparison\CircuitWeave.CWINT06.SignedInt32Comparison.csproj -c Release --no-restore -v:minimal
dotnet run --project tests\CircuitWeave.CWINT06.SignedInt32Comparison\CircuitWeave.CWINT06.SignedInt32Comparison.csproj -c Release --no-build
```
