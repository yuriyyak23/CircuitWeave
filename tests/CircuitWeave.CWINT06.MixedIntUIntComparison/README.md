# CW-INT-06 mixed `int`/`uint` comparison

This standalone fixture exercises all six built-in comparison operators for the exact owned shape `int × uint → bool`, plus an alpha-renamed `<` method. C# binary numeric promotion converts the signed `int` to signed i64 and the `uint` to u64, then interprets the same right-operand bits as signed i64 for comparison. HWIR inputs remain i32/signed and u32/unsigned; comparison operands must be signed i64 and the output bool/u1.

The fixture checks all seven methods over a 7×7 cross-product of signed/unsigned boundary values and 50,000 deterministic full-width input pairs: 350,343 C# oracle comparisons. The C# oracle is compiled independently from the exact embedded source. The `<`→`<=` mutation is detected at equality. Wrong uint sign extension is detected at `(0, uint.MaxValue)`; wrong int zero extension is detected at `(-1, 0)`. Effectful increment, wrong owned signature, and a user-defined operator selected through its exact custom-operand symbol are refused. This is pure combinational behavior with no state, memory, effects, overflow, or faults.

Status is `CandidateOnly`; `sourceRevision=NotEstablished`; strict admission, canonical HWIR, RTL, and publication are `NotRun`. This exact profile does not close S1/U4 or establish full 8080 lowering.

## Replay

SDK `11.0.101` on Core HEAD `200b515aedc280c1978ba96a2fa9dfdd8df4f9b0`:

```powershell
dotnet restore tests\CircuitWeave.CWINT06.MixedIntUIntComparison\CircuitWeave.CWINT06.MixedIntUIntComparison.csproj -v:q
dotnet build tests\CircuitWeave.CWINT06.MixedIntUIntComparison\CircuitWeave.CWINT06.MixedIntUIntComparison.csproj -c Release --no-restore -v:minimal
dotnet run --project tests\CircuitWeave.CWINT06.MixedIntUIntComparison\CircuitWeave.CWINT06.MixedIntUIntComparison.csproj -c Release --no-build
```

Restore/build/run exited `0/0/0`; the Release build had 0 warnings and 0 errors. The [machine-readable results](../../artifacts/csharp-hls/semantic-slices/20261210-cwint06-mixed-int-uint-comparison-r1/results.json) are 1,912 B / SHA-256 `93c13184adf25b69fdf95cde436465c263381fceaba556c8012cec4cc825df4f`. The [current-head receipt](../../artifacts/csharp-hls/semantic-slices/20261210-cwint06-mixed-int-uint-comparison-r1/current-head-recheck-r1.json) pins inputs, results, commands, and logs.

After the final SDK-11 package refresh, root rebuilt and reran this fixture on the final lockfile graph (exit 0/0, 0 build warnings/errors, all 350,343 checks). The [package-refresh recheck receipt](../../artifacts/csharp-hls/semantic-slices/20261210-cwint06-mixed-int-uint-comparison-r1/current-head-package-refresh-r2.json), 2,400 B / SHA-256 `7057207ef89ea5f01499a388f91418d0fcb3446c93a2cfdf9aef726b88d61e92`, binds the exact source/results and package-lock manifest. Root [build log](../../TempEnv/mixed-int-uint-package-refresh-r2/build.log) is 1,750 B / `9046e9283b77c37c84ba9315b7250b7dc44fba180e331b4026c192d478d955dd`; [run log](../../TempEnv/mixed-int-uint-package-refresh-r2/run.log) is 1,912 B / `93c13184adf25b69fdf95cde436465c263381fceaba556c8012cec4cc825df4f`.
