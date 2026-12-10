# CW-INT-06 full-width 32-bit bitwise operations

This isolated S1/U4 fixture checks generic name-independent scalar lowering for signed and unsigned 32-bit `&`, `|`, and `^` methods.

## Semantic scope

- Signed `int32 × int32 → int32` and unsigned `uint32 × uint32 → uint32` for each of AND, OR, and XOR.
- Operand and result widths and signedness must be preserved (`i32` or `u32`). Bitwise operations have no overflow and no fault behavior; all candidates are pure combinational graphs with no state, memory, channels, assertions, or instances.
- Six exact source-owned Roslyn symbols are bound. A type/method/parameter alpha-renamed XOR must normalize to the same typed graph.
- An independently compiled C# oracle checks seven boundary values in a Cartesian matrix and 20,000 deterministic pairs for each method (120,294 pairs total). Independent graph evaluation also checks commutativity and operation-specific identities.
- An XOR-to-OR mutation is detected. Post-increment, a requested signature that mismatches the actual mixed-width `uint`/`ushort` method, and a user-defined overloaded XOR must refuse.
- Positive graphs pass fail-closed CandidateOnly validation and byte-exact Prototype Candidate payload round-trip. This does not claim strict canonical HWIR admission.

## Current result · 2026-12-10

On SDK `11.0.101`, Release build and run both exited 0; build had 0 warnings and 0 errors. All six positive methods remained `CandidateOnly`; source revision is `NotEstablished`, strict admission and canonical HWIR/RTL/publication are `NotRun`.

- [Build log](../../../TempEnv/semantic-slices/20261210-full-width-bitwise32-r1/build.log)
- [Run log](../../../TempEnv/semantic-slices/20261210-full-width-bitwise32-r1/run.log)
- [Old-profile regression build](../../../TempEnv/semantic-slices/20261210-full-width-bitwise32-r1/old-profile-regression/build.log)
- [Old-profile regression run](../../../TempEnv/semantic-slices/20261210-full-width-bitwise32-r1/old-profile-regression/run.log)
- [Pinned results](results.json)

The old-profile regression rebuilt and reran `NameIndependentScalar`; it passed all 65,536 values for each of its three methods.

## Run

```powershell
dotnet build tests\CircuitWeave.CWINT06.FullWidthBitwise32\CircuitWeave.CWINT06.FullWidthBitwise32.csproj -c Release -v:minimal
dotnet run --project tests\CircuitWeave.CWINT06.FullWidthBitwise32\CircuitWeave.CWINT06.FullWidthBitwise32.csproj -c Release --no-build
```
