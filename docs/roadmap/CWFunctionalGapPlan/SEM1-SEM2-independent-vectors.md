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

## ProcessOp plus STA vector

This vector is the finite dispatch boundary between opcode fetch and the pinned
`Ops.STA` transition. It uses one 65536-byte pre-instruction image and the same
register snapshot as the STA vector.

| input | expected value |
|---|---|
| `programCounter` | `0x0100` |
| `accumulator` | `0x5A` |
| `image[0x0100]` | `0x32` (`STA` opcode) |
| `image[0x0101]` | `0x10` |
| `image[0x0102]` | `0x20` |
| image length | exactly `65536` bytes |

The expected ordered read and write trace is

```text
1. opcode read  address 0x0100, value 0x32, memory version 0
2. operand read address 0x0101, value 0x10, memory version 0
3. operand read address 0x0102, value 0x20, memory version 0
4. store        address 0x2010, value 0x5A, memory version 1
5. retirement   PC 0x0103, cycles 13
```

The fetch read is a separate event from the two `ReadImmediate` events. The
store address is the little-endian word formed from the two operand bytes. The
output image changes only at `0x2010`. The expected trace has three reads, one
write, `nextPc == 0x0103`, and `cycles == 13`.

The ProcessOp source pin, exact `Cpu.ProcessOp` symbol, and the canonical BIR
binding for the `0x32` switch arm are required inputs. The expected source
relationship is a direct `0x32` dispatch to `Ops.STA(Memory,Cpu)`. A producer
must retain the source path, symbol ID, source SHA-256, BIR digest, and the
ordinal event list in the same attempt receipt.

### ProcessOp refusal cases

Each case refuses before a state or memory write and returns the input PC,
zero cycles, an empty trace, no write, and no output image.

- image length differs from `65536`
- opcode at `0x0100` is absent, unpinned, or differs from `0x32`
- the `Cpu.ProcessOp` body lacks the exact `0x32` dispatch arm or binds a
  different target method
- the `STA` source, `ReadImmediate`, `ReadAddress`, register receiver, or
  memory setter pin is missing, malformed, or mismatched
- either operand read is reordered, conditional, duplicated, or read from a
  different memory region
- the computed store address is not `0x2010`, the stored byte is not `0x5A`, or
  the write occurs before the second operand read
- a stale invocation, attempt, request, snapshot, source, toolchain, or BIR
  digest is joined to the observation
- timing is missing or differs from the pinned `13` T-state result

The unsupported-opcode refusal must not report a successful fetch-only
transition. SEM2 records the refusal reason and source span with the same
attempt identity so a later retry cannot be mistaken for a successful vector.

## ProcessOp implementation reconciliation

The current `TryEvaluateProcessOp` implementation matches the expected event
order at the observable API boundary. It reads `memory[programCounter]`, rejects
all opcodes except `0x32` before calling `TryEvaluateSta`, and prepends the
fetch tuple to the two STA reads. A failing STA call clears the complete trace,
write, output image, and timing result. The public method preserves the input PC
on every refusal.

The source binder currently proves the presence of a `0x32` switch label and an
invocation whose expression text ends in `STA`. It does not independently prove
that the invocation is the exact `emu8080.Core.Ops.STA(Memory,Cpu)` symbol or
that the switch arm is the selected runtime target. The oracle therefore keeps
exact ProcessOp symbol binding and target identity as an SEM1 input and does not
promote this static text check to a semantic dispatch verdict.

## Cpu.Step retirement vector and pins

The full caller vector admits only the normal bounded path. The exact method IDs
and currently recorded source pins are

| role | method or path | expected pin |
|---|---|---|
| Step caller | `M:emu8080.Core.Cpu.Step(emu8080.Core.Memory)` at `Cpu.cs` | `891C432F8DEF150A8F214EE3B6727A3D1E5D10DE4BCAC0F249E6D6A6CADC6F19` |
| ProcessOp helper | private `M:emu8080.Core.Cpu.ProcessOp(emu8080.Core.Memory,System.UInt16)` | CPU source pin supplied by the sample owner and joined to the same attempt |
| STA callee | `M:emu8080.Core.Ops.STA(emu8080.Core.Memory,emu8080.Core.Cpu)` | `41D058F33C3367954E29E220E9BEBBAEB85D3546E449A8350C5AB68E17693997` |
| immediate helper | `M:emu8080.Core.Registers.ReadImmediate(emu8080.Core.Memory)` | exact source pin supplied by the sample owner |

`StepSourceBinding` requires one non-static `Step(Memory)` method returning
`int`, exactly one normal `ProcessOp` call, `Memory` as its first argument,
and `Registers.ProgramCounter` as its second argument. The normal return must
return the local `cycles`. These facts are source admission pins and do not
supply runtime evidence.

For the accepted input image, expected retirement is the complete ordered
sequence below

```text
1. Cpu.Step enters with PC=0x0100 and A=0x5A
2. Cpu.ProcessOp reads opcode address 0x0100 -> 0x32
3. ProcessOp reads operand address 0x0101 -> 0x10
4. ProcessOp reads operand address 0x0102 -> 0x20
5. ProcessOp stores address 0x2010 <- 0x5A
6. ProcessOp commits PC=0x0103 and cycles=13
7. Cpu.Step returns the same cycles value 13 through its normal return
```

The retirement receipt must bind the Step source pin, ProcessOp source pin,
STA source pin, BIR digest, input image digest, initial register snapshot,
ordered events, returned cycles, and final PC. A Step receipt that contains the
ProcessOp trace without the normal `cycles` return is incomplete.

Interrupt delivery and halted-state returns are outside this bounded normal
retirement vector. If the source contains an interrupt dequeue or halted guard,
their behavior requires a separate vector and policy pin. The normal vector
refuses when those paths can intercept the input without an explicit admitted
policy. It also refuses when Step has zero or multiple ProcessOp calls, a wrong
argument receiver, a non-`int` ProcessOp result, or a return that does not use
`cycles`.

### Fetch and image pin completion

The ProcessOp and Step receipts must carry `inputImageSha256` for the complete
65536-byte pre-instruction image. The digest covers the exact image containing
`0x32` at `0x0100`, `0x10` at `0x0101`, and `0x20` at `0x0102`. The memory
backing implementation pin for `Memory.ReadAddress` and the indexed setter must
also be present and must identify the same `_bytes` storage region. A digest of
only the three observed bytes, a digest derived after execution, or a producer
recomputed image digest is insufficient. Missing or mismatched image or backing
pins refuse before fetch admission.

## Status reconciliation

| surface | current status | evidence boundary |
|---|---|---|
| `TryEvaluateSta` projection | BuildConfirmed / Runtime NotRun | Roslyn Release compilation and static source review |
| `TryEvaluateProcessOp` fetch plus STA | BuildConfirmed / Runtime NotRun | ProcessOp slice compilation and static refusal review |
| `StepSourceBinding` caller admission | BuildConfirmed / Runtime NotRun | exact-source binding compilation and static call-shape review |
| C# reference versus BIR/HWIR/RTL retirement | NotRun | independent artifacts and same-attempt receipt are absent |
| qualification | NotRun | no independent runtime verdict |

The expected vectors remain oracle inputs. They do not convert compilation status
into an execution result. A future receipt must report the exact surface tested
and must not reuse a STA-only observation as a full Step verdict.

## Final oracle consistency check

The expected ProcessOp, STA, and Step vectors are internally consistent. The
fetch is counted once at `0x0100`, `ReadImmediate` contributes the ordered
operand reads at `0x0101` and `0x0102`, and STA contributes the single write at
`0x2010` before PC retirement. The cycle result remains the pinned scalar `13`
through ProcessOp and Step. Refusal clears observable outputs at the ProcessOp
API and prevents a partial fetch-only success.

The remaining required pins are `ProcessOp` source bytes, `ReadImmediate` and
`ReadAddress` source bytes, the full image digest, shared `_bytes` backing
identity, BIR digest, and the same-attempt receipt tuple. Their absence keeps
runtime and retirement equivalence unaccepted.

## Current status alignment

The latest handoff reports the ProcessOp/Step build as `BuildConfirmed` with
`IntegrationPending`. The expected vector therefore remains a source and
semantic admission contract. The missing integration input is the admitted
same-attempt ProcessOp/Step BIR with operation IDs, effect edges, one shared
`Memory._bytes` region, and pinned memory latency, ready/valid, and port limits.
No runtime retirement or equivalence verdict is inferred from the successful
Roslyn build.

## Refusal evidence matrix

| boundary | static refusal evidence | runtime evidence |
|---|---|---|
| fetch / ProcessOp | image must be 65536 bytes, opcode must be `0x32`, malformed ProcessOp binding throws before STA | NotRun |
| STA source and memory | exact STA body, ReadImmediate call, two reads, indexer setter, backing pins, and 65536-byte image are required | NotRun |
| Step caller | one exact Step method, one ProcessOp call, correct Memory and ProgramCounter arguments, `cycles` return, and explicit interrupt/halt refusal text | NotRun |
| retirement integration | admitted BIR, effect edges, memory timing and receipt pins must match the expected vector | NotRun |

A refusal receipt must preserve the input attempt identity, source span or
binding reason, and the original input digest. It must report zero committed
memory writes and must not be upgraded to a successful vector by a later
static build result. The current handoff contains static build evidence only.

## Provenance cross-check

The expected fetch, STA, and retirement observations are anchored to the current
Core source review and the Actual8080 source pins already recorded in this
oracle. The Core handoff identifies the remaining integration evidence as the
admitted ProcessOp/Step BIR, operation IDs, effect edges, shared backing region,
and target memory timing pins. Those inputs are the owner boundary for any
future receipt. No new vector or pin value is inferred from the build output.

## Next open pool

The next open pool is `P0-SEM1/SEM2-RETIREMENT-INTEGRATION`. Its owner is Core
Semantic/CPU for the admitted normal-path ProcessOp/Step BIR and independent
retirement oracle. The missing input is one same-attempt, digest-bound BIR
projection containing opcode fetch, the two ordered STA reads, the single store,
PC+3 retirement, operation IDs, effect edges, and the target memory timing and
port pins. Host/HWBridge owns the later receipt and custody join after Core
supplies that projection. Until this input arrives, the vectors remain
`BuildConfirmed / IntegrationPending / Runtime NotRun`.

## Integration refusal boundary

The retirement integration gate refuses when the submitted BIR omits any fetch,
operand read, store, PC update, operation identity, effect edge, memory backing
identity, or target timing/port pin. It also refuses when the BIR digest does
not match the source pins and input image digest from the same attempt. No
partial schedule or retirement receipt is accepted for these cases.

## Minimum retirement receipt

The next-pool receipt must include invocation and attempt IDs, source and image
SHA-256 values, ProcessOp/STA/Step symbol IDs, BIR digest and version, ordered
fetch/read/write events, memory version transition `0 -> 1`, final PC, cycles,
refusal code when applicable, and producer revision. Missing any field leaves
the receipt unqualified and keeps integration pending.

## No-new-evidence checkpoint

The current source and handoff review provides no new independent pin, receipt,
or runtime observation. Existing vectors and refusal rules remain authoritative
for the documented scope. No value is filled from a build artifact or inferred
from a static source check.
