# CWINT06 Int32-to-byte projections

This isolated `CandidateOnly` fixture exercises two overloads from the exact r6 Csc-captured `emu8080.Core.Utils` source:

- `GetLow(System.Int32):System.Byte`
- `GetHigh(System.Int32):System.Byte`

The checked-in [`CapturedUtils.cs`](Fixtures/CapturedUtils.cs) is byte-identical to r6 run `20261210T104320612Z-11974b5b76ed4eefb81b54796458deaa`'s `csc-inputs/Utils.cs`: 2,501 bytes, SHA-256 `1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6`. The run manifest is pinned at SHA-256 `1276613419453b3a240368df37069bd358830db40f930d6926eed0e63bde8948`. A fixture-only [`RegistersStub.cs`](Fixtures/RegistersStub.cs) supplies the unrelated `Registers`/`Flags` declarations referenced elsewhere in `Utils.cs`; it is not represented as a captured 8080 source file or a complete project/compiler snapshot. Project/source provenance remains `NotEstablished`.

## Semantic profile

Both methods have signed `i32` input and unsigned `u8` output. `GetLow` computes `value & 0xff` as signed `i32`, then performs the source's unchecked narrowing to `byte`. `GetHigh` performs the C# `int` right shift by 8, applies the same `0xff` mask, and narrows to `byte`. The only wrapping is the explicit `i32`-to-`u8` low-bit conversion; shifts and bitwise operations have no arithmetic overflow. The graph contains no state, memory, time, channels, assertions, instances, or faults.

The exact owned Roslyn symbols were selected from a pinned explicit-file compilation with SDK `11.0.101`, language version 15.0, Roslyn `5.12.0.0`. Assertions cover both port types and the typed operation chain, including the `ashr32_mask5` opcode with count 8. In this HWIR opcode, bit 31 defines the arithmetic sign even though the carrier bit-vector is unsigned after a bitcast. An arithmetic-vs-logical shift mutation is not claimed: the final `0xff` mask makes their low-byte results equal.

An independently compiled C# oracle used the same byte-pinned captured `Utils.cs` and the fixture-only stub, without using the candidate graph evaluator. Each method was compared for signed boundary inputs, the complete `0..65535` input domain, and 50,000 deterministic full-width signed `i32` samples. The run reports 231,142 oracle checks across both methods. Namespace/type/method renaming preserved both normalized graphs. Wrong low/high masks and a wrong shift count diverged; an `int`→`long` owned-signature mutation and checked narrowing without a range proof refused. Candidate payload byte round-trips and Prototype validation passed.

The fixture does not establish a strict request/admission, canonical HWIR publication, RTL, source-to-RTL lineage, or any complete 8080 Csc closure. `strictAdmission`, canonical HWIR and RTL remain `NotRun`; qualification is `CandidateOnly`.

## Replay

On SDK `11.0.101`:

```powershell
dotnet build tests\CircuitWeave.CWINT06.Int32ByteProjection\CircuitWeave.CWINT06.Int32ByteProjection.csproj -c Release --no-restore -v:q
dotnet run --project tests\CircuitWeave.CWINT06.Int32ByteProjection\CircuitWeave.CWINT06.Int32ByteProjection.csproj -c Release --no-build
```

Both commands exited 0; build produced 0 warnings and 0 errors. The [build log](../../TempEnv/int32-byte-projection-build-r7.log) is 152 bytes / SHA-256 `899645a9bd35b69f30bcbc45e36111e2668e29b79fc97cce49104a394f17f820`. The [run log](../../TempEnv/int32-byte-projection-run-r6.log) is 3,557 bytes / SHA-256 `4ac4c58d2629bcba4d4e7f1677df689a4ebedc7ea9f806494e1149b57fa48a35`. Machine-readable pins are in [`results.json`](results.json).
