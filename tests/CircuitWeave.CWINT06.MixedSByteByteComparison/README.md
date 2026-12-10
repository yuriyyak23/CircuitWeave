# CW-INT-06 mixed `sbyte`/`byte` comparisons

This focused S1 fixture checks C# binary numeric promotion for six built-in comparisons between signed `sbyte` and unsigned `byte`. Roslyn's typed graph must sign-extend the left `i8` to signed `i32`, zero-extend the right `u8` bit pattern and reinterpret it as signed `i32`, then compare with a one-bit unsigned Boolean result. The exact owned methods are `<`, `<=`, `>`, `>=`, `==`, and `!=`.

A separately compiled C# source oracle checks the complete 256×256 operand domain for every operator and a namespace/type/method/parameter-renamed `<` method: 458,752 comparisons total. `<`→`<=` mutation diverges at equality; changing the byte promotion from zero-extension to sign-extension diverges for `(-1, 255)`. Effectful increment, a wrong owned signature, and a user-defined comparison overload refuse. The graph contains no state, memory, time, channels, assertions, instances, overflow, or fault behavior.

This is bounded `CandidateOnly` fixture evidence only: `sourceRevision=NotEstablished`; strict admission, canonical HWIR, RTL, and publication are `NotRun`. It does not establish general mixed-width comparison support or close S1/U4.

## Current-head recheck

Root rebuilt and replayed the final fixture on Core HEAD `200b515aedc280c1978ba96a2fa9dfdd8df4f9b0`, SDK `11.0.101`; build/run exited 0/0 with 0 warnings/errors. The [current-head receipt](../../artifacts/csharp-hls/semantic-slices/20261210-cwint06-mixed-sbyte-byte-comparison-r1/current-head-recheck-r1.json) pins `Program.cs` (19,356 B / SHA-256 `a9a297ef9c8b0f6295aa02d6c349dd2ef2b44525f0fa49f1285176080d4b529f`), project (869 B / `8e0ae7f6e2c8d1967c34ed50219c98a9787e941017d4e3c2ccfa109fbd00d621`), results (3,658 B / `fc48334065806d887350112a829b3eedeb4334719d8527cefe8a44659c4d9dc2`), and build/run log sizes and hashes. The recheck changes no evidence status: `CandidateOnly`; source revision `NotEstablished`; strict admission/canonical HWIR/RTL/publication `NotRun`.

## Replay

On SDK `11.0.101`:

```powershell
dotnet restore tests\CircuitWeave.CWINT06.MixedSByteByteComparison\CircuitWeave.CWINT06.MixedSByteByteComparison.csproj -v:q
dotnet build tests\CircuitWeave.CWINT06.MixedSByteByteComparison\CircuitWeave.CWINT06.MixedSByteByteComparison.csproj -c Release --no-restore -v:q
dotnet run --project tests\CircuitWeave.CWINT06.MixedSByteByteComparison\CircuitWeave.CWINT06.MixedSByteByteComparison.csproj -c Release --no-build
```

All three commands exited 0; Release build had 0 warnings and 0 errors. The restore log is empty (0 B; SHA-256 `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`). The [build log](../../TempEnv/mixed-sbyte-byte-comparison-build-r5.log) is 152 B / SHA-256 `ec642c42e839f479de7440322768fe3a6944a962a90d410db27d841b27254df2`; the [run log](../../TempEnv/mixed-sbyte-byte-comparison-run-r5.log) is 1,757 B / `541a9ceb15fc6de921a91809c15ed1f442338e03e0060c5921bbac980c9a8f10`. Machine-readable input, source and result pins are in [`results.json`](results.json).
