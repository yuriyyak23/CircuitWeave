# CW-INT-06 unsigned `ulong` logical right shift

This isolated S1/U4 fixture binds exact Roslyn-owned symbols for two alpha-renamed methods with signature `ulong(ulong value, int count)`. The data and result are unsigned 64-bit bit-vectors; the count is a signed 32-bit value. C# `ulong >> int` lowers through count sign-extension/bitcast and `lshr64_mask6`, and uses the low six count bits even for negative values. The operation is total with wrap semantics and has no state, memory, channels, assertions, instances, or other effects.

The fixture checks the typed graph, alpha-renaming, Prototype semantic validation, CandidateOnly payload round-trip and strict `HWI0301` refusal. A separately compiled C# source oracle matches 64 boundary input patterns across counts -129 through 129 (and both `int` extremes) plus 50,000 deterministic vectors. It checks 4,096 `count` versus `count + 64` equivalences and detects arithmetic-right-shift and five-bit-mask mutations. Wrong signed signature, checked narrowing to `int`, and an incrementing shift count refuse.

This is a bounded semantic fixture only. It remains `CandidateOnly`, with `sourceRevision=NotEstablished`; canonical HWIR, RTL, publication, Source→RTL mapping and U8 qualification are not established. The production lowerer was unchanged.

On SDK `11.0.101`:

```powershell
dotnet build tests\CircuitWeave.CWINT06.UnsignedInt64Shift\CircuitWeave.CWINT06.UnsignedInt64Shift.csproj -c Release --artifacts-path TempEnv\semantic-slices\unsigned-int64-shift-8080-independent -v:minimal
dotnet run --project tests\CircuitWeave.CWINT06.UnsignedInt64Shift\CircuitWeave.CWINT06.UnsignedInt64Shift.csproj -c Release --artifacts-path TempEnv\semantic-slices\unsigned-int64-shift-8080-independent --no-build
```

Evidence and exact input pins are recorded under `artifacts/csharp-hls/semantic-slices/unsigned-int64-shift-8080-independent/`.
