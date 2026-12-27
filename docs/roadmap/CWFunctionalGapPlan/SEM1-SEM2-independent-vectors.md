# SEM1/SEM2 · independent expected pins and vectors

Status: `Proposed / NotRun`. This is an independent expected-input and expected-observation sheet for the bounded 8080 STA/Step slice. It does not claim execution, BIR/HWIR/RTL equivalence, or qualification.

## Scope and ownership

- SEM1 owns the semantic oracle for source-to-BIR observations.
- SEM2 owns the stage gate that joins the oracle to one captured attempt and rejects stale or incomplete pins.
- Core owns the semantic producer and BIR version. The CPU/sample owner supplies source and memory bytes. Host/HWBridge supplies the same-attempt capture and custody tuple. Studio is a reader of admitted results.
- `CircuitWeave.Studio.WinUI` is outside this scope.

The source anchor is the Actual8080 sample. Recorded source pins are

| role | path | expected SHA-256 |
|---|---|---|
| Step root | `CircuitWeave-Studio-main/samples/Actual8080/source/emu8080.Core/Cpu.cs` | `891C432F8DEF150A8F214EE3B6727A3D1E5D10DE4BCAC0F249E6D6A6CADC6F19` |
| STA operation | `CircuitWeave-Studio-main/samples/Actual8080/source/emu8080.Core/Ops.cs` | `41D058F33C3367954E29E220E9BEBBAEB85D3546E449A8350C5AB68E17693997` |
| `Utils.GetValue(byte,byte)` | sample `Utils.cs` | `E2BE4D216FF9A1F2243A4993509D668EE544ABAFB0844C4CEF8477032948FA13` |

Pins for `Registers.ReadImmediate`, `Memory.ReadAddress`, the `Memory` indexer setter, `Cpu.Registers`, and `Cpu.Registers.A` must be supplied as exact 64-hex SHA-256 values by the CPU/sample owner. A missing pin is a typed refusal, never a producer-derived fallback. Required method IDs are

```text
M:emu8080.Core.Cpu.Step(emu8080.Core.Memory)
M:emu8080.Core.Ops.STA(emu8080.Core.Memory,emu8080.Core.Cpu)
M:emu8080.Core.Registers.ReadImmediate(emu8080.Core.Memory)
```

## Canonical STA boundary vector

This vector starts after opcode fetch. It is the current implemented boundary for `TryEvaluateSta`.

| input | expected value |
|---|---|
| `programCounter` | `0x0100` |
| `accumulator` | `0x5A` |
| image length | exactly `65536` bytes |
| image bytes | `image[0x0101] = 0x10`, `image[0x0102] = 0x20` |
| all unspecified bytes | unchanged and supplied by the pinned snapshot |

Expected ordered semantic events, with initial memory version `mem_v0`, are

```text
1. read  address 0x0101, value 0x10, memory version 0
2. read  address 0x0102, value 0x20, memory version 0
3. write address 0x2010, value 0x5A, memory version 1
4. commit PC from 0x0100 to 0x0103 using UInt16 wrap semantics
```

Expected return is `cycles = 13`. The returned image differs only at `0x2010` and the caller-owned input image remains unchanged. `reads.Length == 2`, `write == (0x2010, 0x5A)`, `nextPc == 0x0103`, and `nextMemory.Length == 65536`. On any binding, shape, pin, or semantic refusal, expected outputs are `nextPc == 0x0100`, `cycles == 0`, an empty read trace, no write, and an empty output image.

## Full `Cpu.Step` vector

The full Step oracle uses the same bytes with opcode `0x32` at `0x0100`. Expected architectural retirement is

```text
input  PC = 0x0100, A = 0x5A
fetch  read 0x0100 -> 0x32
read   0x0101 -> 0x10
read   0x0102 -> 0x20
write  0x2010 <- 0x5A
retire PC = 0x0103, cycles = 13
```

The fetch makes this distinct from the current STA boundary. The current Core slice deliberately excludes opcode fetch, interrupt queue, dispatch, stalls, and the complete `Cpu.Step` caller. This full Step vector is therefore a SEM1/SEM2 admission target and remains `Blocked / NotRun` until the following inputs arrive

- exact `Cpu.Step` body and selected `0x32` dispatch path bound to one source attempt
- finite interrupt/reset/hold policy for this transaction
- exact memory and register storage identities, including the fetch read
- BIR version, HWIR/RTL artifacts, and independent retirement receipt pins
- target clock/reset and memory port latency/handshake contract

No zero-latency or implicit fetch assumption may fill these gaps. If any input is absent, preserve the normal typed refusal and do not publish a Step verdict.

## Stage-gate and provenance rules

SEM1 accepts an observation only when source pins, method IDs, input image length/digest, initial PC/A, ordered event list, returned PC, cycle count, and semantic BIR digest are all present. SEM2 additionally requires the same `invocationId`/`attemptId`, request and snapshot digests, producer revision, toolchain pins, and a signed receipt. The receipt must distinguish the STA boundary from the full Step vector. Reordering reads, moving the store before the second read, changing the store address/value, or replacing 13 with an unbound timing value is a refusal.

The existing Core source review and Roslyn Release build are provenance only. They do not satisfy either stage gate. Runtime, equivalence, and qualification remain `NotRun`.
