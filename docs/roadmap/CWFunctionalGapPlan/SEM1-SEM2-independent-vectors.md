# SEM1/SEM2 · independent expected pins and vectors

**Proposed / IntegrationPending · Runtime, equivalence and qualification NotRun.**
The tables define expected observations
for one normal Intel 8080 instruction. SEM1 owns the independent comparison and
SEM2 binds each stage to the original attempt. [RepairPlan acceptance](../RepairPlan/06-semantics.md)

## Actual8080 source pins

Studio `c9c5777534fb3bba6b8239f8d1759901ca399175`, relative to
`samples/Actual8080/source/emu8080.Core/`. SHA-256 covers whole working files as
raw bytes, including original line endings. Cpu.cs uses CRLF, Ops.cs and Utils.cs
have mixed endings, Registers.cs and Memory.cs use LF. Join each path to its
captured bytes, exact symbol, source span and compilation owner. Step and
ProcessOp share one file pin. These are local observations pending independent
approval by the CPU/sample owner.

| File | Definition and role | SHA-256 |
|---|---|---|
| Cpu.cs | Registers getter, Step, ProcessOp, opcode selection | `891C432F8DEF150A8F214EE3B6727A3D1E5D10DE4BCAC0F249E6D6A6CADC6F19` |
| Ops.cs | STA body, store, PC update, return | `41D058F33C3367954E29E220E9BEBBAEB85D3546E449A8350C5AB68E17693997` |
| Registers.cs | A, ProgramCounter and ReadImmediate | `72733CF51B25ABBA2A22E220BDF12FCF018FCAFC8A8B2E1D79571A3157B901D6` |
| Memory.cs | _bytes, indexer get/set and ReadAddress | `08317EAD3470558F79B9E3444F0A7C894FED36FB637CA27ED67EAAB95565506F` |
| Utils.cs | GetValue(hi, lo) | `E2BE4D216FF9A1F2243A4993509D668EE544ABAFB0844C4CEF8477032948FA13` |

```text
M:emu8080.Core.Cpu.Step(emu8080.Core.Memory)
M:emu8080.Core.Cpu.ProcessOp(emu8080.Core.Memory,System.UInt16)
M:emu8080.Core.Ops.STA(emu8080.Core.Memory,emu8080.Core.Cpu)
M:emu8080.Core.Registers.ReadImmediate(emu8080.Core.Memory)
M:emu8080.Core.Memory.ReadAddress(System.Int32)
P:emu8080.Core.Memory.Item(System.Int32)
M:emu8080.Core.Utils.GetValue(System.Byte,System.Byte)
```

## Independent expected vector

For this document the unspecified bytes are fixed to zero so the image has one
reproducible digest. Hash raw bytes in ascending address order, including all
65,536 bytes. This proposed image requires CPU owner approval before admission.
The expected values follow directly from the sample source and the selected
input bytes. The compiler trace supplies the observed side of the comparison.

| Image | All nonzero bytes in hex | SHA-256 |
|---|---|---|
| Input v0 | 0100=32, 0101=10, 0102=20 | `A9C979DED871CDDF30D17DC39A0408638B32CA52A0782945D46521F80FC079F3` |
| Output v1 | 0100=32, 0101=10, 0102=20, 2010=5A | `ABCD26EF4937EC5EB5AE0196BA42412E55E2BE844A5C90E91C3B1D4D7EF28636` |

Enter with PC=`0100h`, A=`5Ah`, `IsHalted=false`, interrupts disabled,
queue empty and `interruptEnableDelay=0`. Use the same Cpu, Registers and
Memory instances throughout. The normal Step path preserves A, other registers,
flags, interrupt state and ports. The Core helper receives PC/A and a private
image snapshot. The C# reference writes the live sample memory.

| Order | Expected observation | Source derivation |
|---|---|---|
| 1 | Fetch R[0100h]=32h, v0 | Cpu.cs L70–72, L123 reads memory[loc] once and selects STA |
| 2 | Read R[0101h]=10h, v0 | Registers.cs L57–58 passes UInt16(PC+1) to Memory.ReadAddress |
| 3 | Read R[0102h]=20h, v0 | Memory.cs L25–29 reads low then high. Utils.cs L48 combines (20h << 8) OR 10h = 2010h |
| 4 | Store W[2010h]=5Ah, v0 → v1 | Ops.cs L525–526 copies A via Memory.cs L19–22 to the same _bytes. All other bytes agree with v0 |
| 5 | PC=0103h, A=5Ah, result 13 T-states | Ops.cs L527–528 adds three once and returns 13. ProcessOp forwards that result |
| 6 | One normal Step retirement returning 13 | Cpu.cs L64–67 returns cycles with delay zero |

The 13 T-states cover the instruction including fetch. FPGA clock count and
wait-state behavior require a target policy and schedule. Count each accepted
memory effect once across stalls.

## Independent obligations by boundary

| Surface | Required independent input | Observation and refusal criterion | Owner |
|---|---|---|---|
| SEM1 source | Approved file pins above, exact project/assembly, symbol spans, ordered compiler inputs, options, references, initial registers, image and policy | Bind Step → ProcessOp(memory, Registers.ProgramCounter) → 32h arm → Ops.STA(memory, this). Reject stale bytes, wrong receiver, alias substitution or ambiguous target | CPU/sample and capture owner |
| STA BIR | Independent typed graph for events 2–5, versioned source map and memory identity | Two ordered reads, one write, PC commit and Int32 13. Reject reversed operands, extra effects or a split backing | Core Semantic supplies projection, SEM1 supplies expected graph |
| ProcessOp BIR | Same snapshot and STA lineage with explicit fetch and dispatch predicate | Events 1–5. Reject missing or duplicate fetch, store before high byte, wrong version or a fetch tuple supplied solely by API trace formatting | Core Semantic and SEM1 |
| Step retirement | Independently frozen initial and final state, normal-path policy, ordered effects and return selector | Events 1–6. Compare image bytes, state delta, exactly one retirement and returned 13. Reject partial commit, duplicate delivery or HALT/interrupt interception | Independent CPU qualifier |
| SEM2 stage admission | Original invocation/attempt, request, snapshot, source, image, semantic profile, toolchain, producer, BIR version and canonical bytes with length/SHA-256 | Recompute each digest over its own bytes. Bind distinct artifacts via lineage in the same attempt. Reject stale joins, missing stages or substituted observations | Host/HB and Core Verification |
| FG-05/06 schedule | Same admitted graph, operation IDs, widths, effect edges, retirement selector, memory latency, handshake and port limits | Check schedule and variant certificates against observed completion and target policy. Reject unsupported timing or capacities | Scheduler and target owner |

## Proposed wrap and self-overwrite vectors

These values are derived from the pinned Actual8080 source and the stated
initial bytes. They are proposals for the CPU/sample owner and independent
semantic qualifier to approve. The SHA-256 values cover the complete raw
65536-byte image in ascending address order. Every unlisted byte is zero.
Both cases use A=`5Ah`, a non-halted CPU, disabled interrupts, an empty queue
and interrupt-enable delay zero. Freeze the other register, flag and bus inputs.

| Case | PC | Input nonzero bytes | Input SHA-256 | Expected output SHA-256 |
|---|---|---|---|---|
| Wrap | `FFFEh` | `FFFE:32 FFFF:10 0000:20` | `9E93C711F9B019741ECCDABD29D3D26340FED1C4CB303B62B05A1B5E8C3F63D5` | `1C16344ACBDA0230A3F7EB12E0C8748FA909046AC564CBA627EBBB4422369C82` |
| Self-overwrite | `0100h` | `0100:32 0101:01 0102:01` | `C78C49340143C702E0227AD6955C3A534E2B36E884FDB66E2AAA5EB07F0AFC6E` | `F33C058552859075E832C3640A9E8BE37E10AD9B068829F368AB0B16015A2AD4` |

For wrap, expect fetch `(FFFE,32)`, low read `(FFFF,10)`, high read
`(0000,20)`, store `(2010,5A)`, PC=`0001h`, A unchanged and return 13
T-states. `ReadImmediate` wraps the UInt16 operand address and the unchecked
PC update wraps after adding three.

For self-overwrite, expect fetch `(0100,32)`, low read `(0101,01)`, high read
`(0102,01)`, then store `(0101,5A)`, PC=`0103h`, A unchanged and return 13
T-states. Both reads observe v0 before the write advances to v1. The input image
is independently retained for comparison. Each output differs only at its store
address.

<a id="c624-mixed-proposed-vectors"></a>

## C624 · Proposed mixed STA → CMA → STA → NOP vectors

**Proposed · SourceReviewed · Execution NotRun.** The five raw Actual8080 source files match the pins above at Studio `af339ae12977c6fcb56a3b25c65c63a3f19c9373`, tree `aa4bac7003e4d3c6e14aa0531b6f83c4ab65c5df`. The sample path has no local diff. The additional exact methods are `M:emu8080.Core.Ops.CMA(emu8080.Core.Memory,emu8080.Core.Cpu)` and `M:emu8080.Core.Ops.NOP(emu8080.Core.Memory,emu8080.Core.Cpu)`. Dispatch is the literal `0x32`, `0x2F`, `0x32`, `0x00` sequence through the same Step and ProcessOp. CMA complements A and increments PC once, NOP only increments PC, and both return 4. STA reads low before high, writes A once, advances PC by three and returns 13.

For both vectors use A=5A, a non-halted CPU, disabled interrupts, an empty queue, interrupt-enable delay zero and unchanged remaining architectural state. Use the same CPU, Registers and Memory instances throughout. The wrap vector requires unchecked UInt16 increment semantics in the approved compiler inputs. Lay out the eight bytes `32 10 20 2F 32 11 20 00` at successive UInt16 addresses starting at the indicated PC. Every other byte is zero. SHA-256 covers all 65,536 bytes in ascending address order.

| Start PC | Initial v0 SHA-256 | v1 after W[2010]=5A | v2 after W[2011]=A5 |
|---|---|---|---|
| 0100 | `a0f283cdff780550c935fe436523c146ae325f98fb63f199a400bed93d9067f3` | `6da089c088eb23c3301f28c190f1c447eb8e23beac06fd77c497a650c5a5d1d8` | `af2044ae15e7915e321c7a108163d93f3d6b8a06d7a9c86dfe7bc1775289e1b9` |
| FFFC | `8f80c7932f066bba9e52c34f69e9b0705b237725239427ffc15aebc1ce8c1234` | `f3dbc34b42756d1322f5fece9acddcd803cd05c66ef333472ac0ab09d9e57e50` | `fc8a53179ca0eafca455d5f6ecccd79275fa5283fb089fc1b22afbb7b4140f59` |

All addresses and values below are hexadecimal. T-states are architectural.

| Ordinal | PC → next PC, normal / wrap | A → next A | Ordered reads, normal / wrap | Write and image version | T-states |
|---|---|---|---|---|---|
| 0 | 0100→0103 / FFFC→FFFF | 5A→5A | 0100:32, 0101:10, 0102:20 / FFFC:32, FFFD:10, FFFE:20 | 2010:5A, v0→v1 | 13 |
| 1 | 0103→0104 / FFFF→0000 | 5A→A5 | 0103:2F / FFFF:2F | None, v1→v1 | 4 |
| 2 | 0104→0107 / 0000→0003 | A5→A5 | 0104:32, 0105:11, 0106:20 / 0000:32, 0001:11, 0002:20 | 2011:A5, v1→v2 | 13 |
| 3 | 0107→0108 / 0003→0004 | A5→A5 | 0107:00 / 0003:00 | None, v2→v2 | 4 |

CPU/sample owner approves these proposed images, precise source locations, compiler configuration and reference closure. Host/HB binds the approved SEM2 bytes, invocation, capture and independent pins for one attempt. Core admission, preview, retain/cold-open, the two HWIR variants and EXT03 remain pending their own inputs and observations. [Acceptance queue](../../TEST_TODO.md#c624--mixed-proposed-sem-vectors).
