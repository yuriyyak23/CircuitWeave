# CW-INT-06 signed `sbyte` arithmetic shift

This focused S1/U4 fixture checks the exact built-in source form
`unchecked((sbyte)(value >> count))` with an `sbyte` value and `int` count.
Roslyn must bind the owned `sbyte(sbyte,int)` method, promote the left operand
to signed `int32`, perform arithmetic right shift using the C# low-five-bit
count mask, then unchecked-truncate the result to signed `i8`. The candidate
is pure combinational HWIR; state, memory, channels, assertions and instances
are absent. Qualification remains `CandidateOnly` and source revision remains
`NotEstablished`.

Two alpha-renamed methods must produce the same normalized typed graph. A
separately emitted C# oracle checks every signed-byte input for counts `-64..64`
and thirteen additional extreme/boundary counts (36,352 value/count vectors).
The runner also checks 16,384 `count` versus `count + 32` equivalences. It
detects signed-promotion→zero-extension, arithmetic→logical shift, mask-5→mask-6
and missing-truncation mutations; checked narrowing and an effectful incremented
count must refuse. These checks do not promote the general scalar profile or
establish strict canonical HWIR, RTL, source provenance, or U8 qualification.

On SDK `11.0.101`:

```powershell
dotnet build tests\CircuitWeave.CWINT06.SignedSByteShift\CircuitWeave.CWINT06.SignedSByteShift.csproj -c Release -v:minimal
dotnet run --project tests\CircuitWeave.CWINT06.SignedSByteShift\CircuitWeave.CWINT06.SignedSByteShift.csproj -c Release --no-build
```

Build and run each exited 0 with 0 warnings/errors. Logs are retained under
[`artifacts/csharp-hls/semantic-slices/20261210-cwint06-signed-sbyte-shift-r1`](../../artifacts/csharp-hls/semantic-slices/20261210-cwint06-signed-sbyte-shift-r1/): build 1,895 bytes / SHA-256 `bef8d0fa2fe19569f43b4108454e32f44e5eea57d055ac72fb138e907bfee028`; run 234 bytes / `f141415d22f14f99f01a07e08c070bd4c69fd4bf8be647e0633df4e1d2b8f939`.
