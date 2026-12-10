# CW-INT-06 signed `long` arithmetic right shift

This isolated S1/U4 fixture binds exact Roslyn-owned symbols for two alpha-renamed methods with signature `long(long value, int count)`. The built-in `long >> int` operation must use signed `i64` data and signed `i32` count, sign-extend/normalize the count to the 64-bit bit-pattern operation, apply arithmetic `ashr64_mask6`, and return signed `i64`. C# uses the low six count bits, including for negative counts; the operation is total with bit-vector wrap semantics and has no state, memory, channels, assertions, instances, or other effects.

The fixture checks the typed graph and name-independent normalization, runs Prototype semantic validation and a byte-exact CandidateOnly payload round-trip, and confirms strict validation still refuses the synthetic `NotEstablished` source revision (`HWI0301`). A separately compiled C# source oracle matches 50,198 boundary and deterministic vectors. It checks 704 `count` versus `count + 64` equivalences and detects logical-right-shift and five-bit-mask mutations. Checked narrowing to `int` and an incrementing shift count refuse. This is a bounded semantic fixture only: status is `CandidateOnly`, source revision is `NotEstablished`, and no strict admission, RTL, publication, or U8 qualification is claimed.

On SDK `11.0.101`:

```powershell
dotnet build tests\CircuitWeave.CWINT06.SignedInt64Shift\CircuitWeave.CWINT06.SignedInt64Shift.csproj -c Release -v:minimal
dotnet run --project tests\CircuitWeave.CWINT06.SignedInt64Shift\CircuitWeave.CWINT06.SignedInt64Shift.csproj -c Release --no-build
dotnet build tests\CircuitWeave.CWINT06.SignedSByteShift\CircuitWeave.CWINT06.SignedSByteShift.csproj -c Release --no-restore -v:minimal
dotnet run --project tests\CircuitWeave.CWINT06.SignedSByteShift\CircuitWeave.CWINT06.SignedSByteShift.csproj -c Release --no-build
```

All four commands exited 0. Both builds reported 0 warnings and 0 errors. The 8-bit signed-shift regression also passed its 36,352 C# vectors, 16,384 mask-wrap checks, mutation checks, and checked/effectful refusals. Logs and hashes are retained under `artifacts/csharp-hls/semantic-slices/20261210-cwint06-signed-int64-shift-r1/`.
