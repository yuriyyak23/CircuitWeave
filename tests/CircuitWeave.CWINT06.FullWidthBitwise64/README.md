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

On SDK `11.0.101`, Release build and run both exited 0; build had 0 warnings and 0 errors. The `FullWidthBitwise32` and `FullWidthUncheckedMultiply` Release build/run regressions also exited 0. Status is `CandidateOnly`, source revision `NotEstablished`, strict admission and canonical HWIR/RTL/publication `NotRun`.

- [Pinned results](results.json)
- Logs are stored under `artifacts/csharp-hls/semantic-slices/20261210-full-width-bitwise64-r1/` and duplicated under `TempEnv/semantic-slices/20261210-full-width-bitwise64-r1/`.

## Run

```powershell
dotnet build tests\CircuitWeave.CWINT06.FullWidthBitwise64\CircuitWeave.CWINT06.FullWidthBitwise64.csproj -c Release -v:minimal
dotnet run --project tests\CircuitWeave.CWINT06.FullWidthBitwise64\CircuitWeave.CWINT06.FullWidthBitwise64.csproj -c Release --no-build
```
