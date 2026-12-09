# CW-INT-06 checked and wrapping arithmetic

This standalone fixture probes bounded scalar add/sub and multiplication without the monolithic Roslyn suite. Unchecked `byte` and `sbyte` multiplication uses C# `int32` promotion followed by explicit unchecked narrowing to 8 bits (modulo 256); the independent exact-source oracles cover all 65,536 ordered input pairs for each type. It also checks the existing unchecked add/sub profile, CandidateOnly validation and byte-exact payload round-trips, and detects `mul`→`add` plus add→sub mutations.

The mixed-width method `MulU8U16(byte, ushort) -> byte` checks the precise C# rule: both nonnegative operands promote to signed `int32`, unchecked multiplication (whose input product fits `int32`) then narrows modulo 256 to `byte`. Its HWIR must contain explicit promotion, signed i32 `mul`, and truncation to u8. An exact-source oracle covers a six-byte-value × full-ushort boundary grid plus 65,536 deterministic pairs. CandidateOnly validation/payload round-trip and a `mul`→`add` mutation are checked.

Checked add/multiply without input-range proofs and an effectful post-increment operand must refuse. All candidates remain `CandidateOnly`; strict provenance validation refuses because source identity is unestablished. Therefore canonical HWIR serialization/strict round-trip is `NotRun`; the byte-exact round-trip here is only for the versioned CandidateOnly payload. This fixture does not establish general C# overflow support, source provenance, canonical HWIR, RTL, or 8080 route admission. Run with:

```powershell
dotnet run --project tests/CircuitWeave.CWINT06.CheckedArithmetic/CircuitWeave.CWINT06.CheckedArithmetic.csproj -c Release
```
