# CW-INT-06 full-width 64-bit bitwise operations

This isolated S1/U4 fixture checks generic name-independent scalar lowering for signed and unsigned 64-bit `&`, `|`, and `^` methods.

## Semantic scope

- Signed `long`/`i64 × i64 → i64` and unsigned `ulong`/`u64 × u64 → u64` for each of AND, OR, and XOR.
- Operand and result widths and signedness must be preserved. Bitwise arithmetic has no overflow or fault; the canonical operation graph is pure combinational with no state, memory, channels, assertions, or instances.
- Six exact source-owned Roslyn symbols are bound. A type/method/parameter alpha-renamed signed XOR must normalize to the same graph. Changing the XOR root from signed `i64` to unsigned `u64` must change the typed graph.
- An independently compiled C# oracle checks seven boundary bit patterns in a Cartesian matrix and 20,000 deterministic pairs for each method (120,294 pairs total). Signed oracle calls reinterpret each tested 64-bit bit pattern as `long`; graph evaluation uses `BigInteger` and truncates output to the low 64 bits before comparing bit patterns.
- Independent graph evaluation also checks commutativity and operation-specific identities. An XOR-to-OR mutation and a source `u64`→`i64` type mutation are detected.
- Post-increment, a requested equal-width signature that does not match the owned mixed-width `ulong`/`uint` method, and a user-defined overloaded XOR refuse.
- Positive graphs pass fail-closed CandidateOnly validation and byte-exact Prototype Candidate payload round-trip. No strict canonical HWIR admission is claimed.

## Current result · 2026-12-10

Current-tree replay on SDK `11.0.101` completed the Release build and fixture with exit 0. The dependency build reported 1,848 warnings and 0 errors; the warnings are retained in the pinned log rather than reported as a warning-free build. The fixture passed 120,294 independent C# oracle pairs across six exact owned i64/u64 symbols, the alpha-renamed and metamorphic cases, and detected the XOR-to-OR mutation. The effectful, mismatched-signature and overloaded-XOR cases refused. This replay covers only the 64-bit bitwise fixture; it does not refresh sibling fixture evidence. Status is `CandidateOnly`, source revision `NotEstablished`, strict admission and canonical HWIR/RTL/publication `NotRun`.

- [Current-tree results](../../artifacts/csharp-hls/semantic-slices/20261210-full-width-bitwise64-r1/results.json) (3,104 B / SHA-256 `cccde65d3cf4e3e1526d81e958ae4ddacfdc3a1c7473fef8ed9ffa4a6895ead3`). Source pins in the result bind the exact project and `Program.cs` bytes used for this replay.
- [Build log](../../TempEnv/goal-full-width-bitwise64-recheck-20261210-r1/build.log), 1,483,204 B / SHA-256 `499010d1924023dee83490868c3352f6abb8a47f4e45cba12ed7299668182fb6`; [run log](../../TempEnv/goal-full-width-bitwise64-recheck-20261210-r1/run.log), 294 B / `701f88a93cf322b7e552d9c99acd0a4889610fb1bf44bb39a1f4bfcf5ca58d52`.

## Run

```powershell
dotnet build tests\CircuitWeave.CWINT06.FullWidthBitwise64\CircuitWeave.CWINT06.FullWidthBitwise64.csproj -c Release -v:minimal
dotnet run --project tests\CircuitWeave.CWINT06.FullWidthBitwise64\CircuitWeave.CWINT06.FullWidthBitwise64.csproj -c Release --no-build
```
