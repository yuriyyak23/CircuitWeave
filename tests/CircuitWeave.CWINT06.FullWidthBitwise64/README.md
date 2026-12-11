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

## Current result · 2026-12-11

Current-tree replay on SDK `11.0.101` completed the Release build and fixture with exit 0. The held-out `ComposeU64` method composes the already admitted pure `xor`, `and`, and `or` shapes; the generic candidate retained three typed unsigned 64-bit operations. An independently compiled exact-source C# oracle matched 20,049 boundary/deterministic vectors for the composition, in addition to the six primitive i64/u64 symbols. A composition mutation was detected. Existing signedness/width, alpha-renaming, metamorphic, effectful, mismatched-signature and overloaded-XOR checks passed. The fixture does not establish a frontend language claim: status is `CandidateOnly`, source revision `NotEstablished`, strict admission and canonical HWIR/RTL/publication `NotRun`.

- Core HEAD: `1df432870cbba982643c78d2015170b286fdb6e1`; fixture source SHA-256 `aed148e76908c13bb80a56da5d72690c788917e9afab87619aad7b4477adbbe5`, project SHA-256 `8adb3eed8584a5b72cefac4431bfe82308ea9c469e86b1bc4cbbe7056966da1a`. Build/run command exits: `0/0`; observed .NET SDK `11.0.101`.
- [Isolated build log](../../TempEnv/semantic-slices/20261211-fullwidth-composition-r2/build.log), 1,482,095 B / SHA-256 `1a40ad400464478aa58dce74bc44bd4446029088af2f94a1d4e2338e043ec38c`; [run log](../../TempEnv/semantic-slices/20261211-fullwidth-composition-r2/run.log), 333 B / `66fafb48f6acf57adf702c0033656180baeae84f8661039104e33943ae1bb085`.

## Run

```powershell
dotnet build tests\CircuitWeave.CWINT06.FullWidthBitwise64\CircuitWeave.CWINT06.FullWidthBitwise64.csproj -c Release -v:minimal
dotnet run --project tests\CircuitWeave.CWINT06.FullWidthBitwise64\CircuitWeave.CWINT06.FullWidthBitwise64.csproj -c Release --no-build
```
