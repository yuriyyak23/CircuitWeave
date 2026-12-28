# SEM1/SEM2 · independent expected pins and vectors

**Proposed / IntegrationPending · Runtime, equivalence and qualification NotRun.**
Static review at Core `13e0c5bba6f329e556a93c82b736fa959342cd53`. Historical
Roslyn Release builds cover compilation. The tables define expected observations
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

## Static admission and refusal evidence

The reviewed Core HEAD has two source admission obstacles. The concurrent
FG-03 edits below supersede the first guard locally. Recheck both file pins
when consuming this review.

- `StepSourceBinding.cs` L55–60 expects a property reference for ProgramCounter.
  Registers.cs L17 declares a UInt16 field. The pinned sample therefore fails
  the argument guard before the dispatch check. `PinnedStep` carries source
  metadata and interrupt/halt reasons. Its normal-path flag describes admission.
  The local StepSourceBinding.cs (`93557A4865C19E7294D6D59C5E8FEBA2E020FBC5E1045EF31556DD4311021F5C`)
  accepts the UInt16 field and checks the selected STA arm after calling
  ProcessOpSourceBinding. The earlier label check blocked that call path
  at ProcessOpSourceBinding.cs `72482F730F74876B955FDAC05A0EF8047E5002A4781D4A81BA510330450AE952`.
- `ProcessOpSourceBinding.cs` L28–33 searches for `SwitchLabelSyntax` while
  Cpu.cs L70–123 uses a switch expression with a `SwitchExpressionArmSyntax`.
  Even if symbol resolution succeeds, the label check rejects this source
  before fetch. The independent search for a call ending in STA also leaves
  the selected arm, target symbol and arguments to be proven.
- `PinnedProcessOp.cs` reads the opcode directly from the image after binding,
  calls `TryEvaluateSta` for 32h and prepends the fetch tuple on success.
  `PinnedSta.cs` produces the two operand reads and separate write. Proving
  their relative order requires BIR effect edges and an observed ordered trace.
- Local PinnedStep.cs (`07ADD08B4CA51D8322EBCBD30B88173AD36317B0314F9212653170CDA2FCC892`)
  proposes TryEvaluateStep with a private image copy. Success requires one store,
  three reads and a full output image. StepRetirement reports NextPc, Cycles,
  NextMemory, Reads and Write. Compare the remaining architectural state
  independently. The local files require revision-specific build evidence.

Final working-tree recheck found a concurrent ProcessOp binder update at
`C22D4DEF872E0408EDB9D7ABCB817A487D49E27302A756F16D5C1924EA721C63`.
It matches the memory switch expression and resolves the owned STA symbol
with the same Memory argument and Cpu receiver. The label mismatch above
belongs to the earlier pin. Local PinnedStep also advanced to
`0B00FF22C550496F426EECA2FD6DF9706877B6245B4AD25C249C9473ECEDEA81`.
These source changes leave sample admission and retirement verification NotRun.

| Boundary | Condition | Required evidence |
|---|---|---|
| Evaluator refusal | Wrong image extent, binding failure, or unsupported opcode after successful binding | On handled false return preserve input PC, cycles=0, empty reads and nextMemory, null write, diagnostic. ProcessOp prefixes its own errors with `FG-06 ProcessOp` and forwards delegated `FG-02/04 STA` refusals. An empty trace can follow an internal opcode read |
| Caller admission | Interrupt delivery, halt, unsupported delay, invalid call or return shape | Local Step rejects enabled plus pending interrupt, halt, nonzero delay, wrong length, owner or pin mismatch, binding failure and incomplete retirement. Expect false, null retirement and FG-03 Step diagnostic or delegated reason. The sample's halted path returns 4. Interrupt delivery can call RestartAt. Both require separate scope. Cancellation propagates separately |
| SEM1 comparison | Missing/reordered/extra access, incorrect PC/A, cycles, address, data or return | Preserve the observed trace and first differing ordinal with expected and observed values, including any partial write |
| SEM2 evidence | Missing expected pin, wrong attempt, stale source, mismatched graph or incomplete timing for scheduling | Record failed stage, reason and available input identities. Preserve the observed state and prior accepted result. Mark downstream admission blocked |

A successful receipt binds the surface, invocation/attempt, input pins, graph
identity where applicable, ordered events, output digest, PC and timing.
A refusal carries the available pins, stage, diagnostic and commit evidence.
A pre-lowering refusal may have no BIR. Record unavailable observations as
unknown. Zero committed writes requires independent observation. StrictIndependent
also requires scoped signed receipts under the applicable policy.

## Memory calendar and transfer oracle

The Actual8080 source fixes data, ordering, PC and 13 T-states. For the
timing comparison, take the published HB protocol in handoff
`fg04-hb-memory-timing-v1` as a conditional input pending target approval.
Assume one outstanding request, both ready signals high, and no reuse of
the slot on the response transfer edge. A read accepted at edge k publishes
valid after k+L. Sampling pre-edge valid gives consumption at k+L+1.
Presentation between ticks gives the next acceptance at k+L+2. A write
commits at k. With L=1 and first acceptance at edge 1, adding three for
each successive request yields 1/4/7/10. These predictions precede comparison
with the implementations and remain NotRun.

### Candidate comparison

Raw working-tree SHA-256 at Core `13e0c5bba6f329e556a93c82b736fa959342cd53`
and HB `cc07c45de2233c8e9921f8175bf9ec234577f288` with local edits.

| File | SHA-256 |
|---|---|
| StepStaScheduleContract.cs | `CA71FE8053D0468851628B117DDAED2303E64B30F7AA5C8A3B9524CC65BCA99B` |
| MemoryHandshakeLatencyModel.cs | `CB10CE86A086BD623BED3D92EE6641E361EB2FF514E103A15934276CF31A91BC` |
| MemoryHandshakeLatencyContracts.cs | `0E9672E66F61C427F27345E38A130C06308B468206553C95C6ACB8DBBA3BEFC1` |

The previous calendar reader used read latency directly. The revised
CheckMemoryCalendar requires explicit readConsumptionLatencyCycles at least
as large as the valid latency. Omitting it predicts refusal. The candidate
still issues at 0/1/2/4, completes at 1/2/3/5 and retires at 13. For HB
use valid latency 1, consumption 2, commit 0, shared issue interval 3
and zero wait under the stated ready assumption. Expect refusal at the
first read latency comparison given matching intent and certificate.
The write latency and issue spacing also conflict independently.
HB Timing exposes the same minima via NoStallReadConsumptionLatencyCycles and NoStallIssueIntervalCycles. A target
guarantee is required to establish a maximum wait.

### Expected HB transfers with L=1 and ready held high

Start a fresh model with the pinned v0 image and cycle zero. Present the next
request between ticks as soon as the slot is free. Consumer decisions may use
the preceding edge's transfer. The table covers the HB model boundary.

| ID | Request and data | Accepted edge | First valid post-edge | Consumed or committed edge |
|---|---|---:|---:|---:|
| 1 | Fetch 0100h → 32h | 1 | 2 | 3, ReadConsumed |
| 2 | Low 0101h → 10h | 4 | 5 | 6, ReadConsumed |
| 3 | High 0102h → 20h | 7 | 8 | 9, ReadConsumed |
| 4 | Store 2010h ← 5Ah | 10 | — | 10, WriteCommitted |

Expect one committed write and the pinned v1 image. The HB model supplies
memory transfers. Step PC=`0103h`, 13 T-states and one retirement require
separate comparison at the CPU boundary. Mapping calendar cycle 0 to HB edge 1
still predicts the second request at edge 2, when the first occupies the slot.
Treat this pairing as incompatible until the scheduler supplies a new
calendar or the target owner supplies a different protocol.

### Backpressure and refusal evidence

| Scenario | Expected model result | Admission consequence |
|---|---|---|
| First request ready low at edge 1 only | Request ID, address and op held. Fetch accepts/publishes/consumes at 2/3/4. Later accepts at 5/8/11 | Requires request-wait evidence |
| Response ready low at edge 3 only | ID 1, 0100h and 32h remain stable. ReadConsumed at 4. Later accepts at 5/8/11 | Requires response-wait evidence. The fixed calendar requires a zero-wait bound |
| TryPresent low byte before fetch consumption | False while slot busy. No accepted transfer for the attempted ID at that edge. The ID can be presented after consumption | Reject a trace that counts presentation or post-edge valid as a completed read |
| Request ready low on edge 10 for the store only | Pending store remains stable with zero committed writes until edge 11. Edge 11 commits once. A repeated accepted ID is refused | Reject early, duplicate or wrong-address commits |

Bind each request ID to its BIR operation ID, backing and version, and retain
the ready/valid samples, acceptance and completion edges, data, and final
memory digest. Derive PC and retirement from the bound sequencer. Core
Scheduling and Target/Memory own the issue/accept/publish/consume/commit
mapping, outstanding depth, shared port capacity and both wait bounds.

## Next open pool

P0 FG-03/04 → FG-05/06. Core Semantic owns sample admission and the normal
Step projection with a single memory region and explicit fetch. CPU/sample and
the independent qualifier supply the approved snapshot and retirement reference.
Scheduler integration requires that projection with operation IDs, effect order,
timing rows and port bounds. Host/HB joins the original attempt. Runtime,
equivalence and qualification are `NotRun`. [CPU schedule](03-cpu-schedule.md)

## Serial schedule and dispatch review

Core HEAD `b5540bb8a7e385649eb82e5491d869160429c533`, source review only.
`StepStaScheduleContract.cs` raw SHA-256 `909138B545EEED38EF91C4D621AB8EA18AF3DB1010FBD2DDA698C5DE8285635A`.
`ProcessOpSourceBinding.cs` raw SHA-256 `C22D4DEF872E0408EDB9D7ABCB817A487D49E27302A756F16D5C1924EA721C63`.
For the conditional HB profile L=1, zero waits, shared issue interval 3 and
one-cycle address and PC units, `CreateSerial` assigns reads 0/3/6, address
assembly 8, write 9, PC operation 10 and retirement 11. Adding one to the
memory issue indices gives HB acceptance edges 1/4/7/10. These are schedule
expectations conditional on the specified memory and FU profile. The CPU
source oracle separately requires the ordered values, PC=0103h and 13 T-states.
Neither clock cycle 11 nor 13 proves the other timing measure.

The corrected binder examines the switch expression over `memory[loc]`,
selects constant arm 32h, and requires the owned `Ops.STA(memory, this)`
symbol. This matches the selected source arm under the pinned sample. The
comparison is static. BIR lineage, actual transfer timing and retirement remain
NotRun. At the earlier source pin `CheckMemoryCalendar` rebuilt the fixed `Create` candidate. The later serial reader recheck below supersedes that observation.

## Serial reader recheck

Core HEAD `b5540bb8a7e385649eb82e5491d869160429c533`, local
`StepStaScheduleContract.cs` SHA-256 `280B89DA289974ED2C8E20C829A7326F66F8EE72B9BCE3F2FD1D99305FCC90AC`.
`CheckMemoryCalendar` now reconstructs `CreateSerial` from independently
supplied intent and target plus operation profiles taken from the submitted
problem. It verifies the certificate and compares reconstructed digest,
assignments, retirement and calendar. The earlier statement that the reader
only rebuilds `Create` is superseded for this source pin. The address and PC
profiles still require independent target approval, and reconstruction does
not independently map schedule-local IDs to actual BIR operations. The source
oracle and the conditional HB transfer table above remain the expected values.
No runtime or certificate acceptance is claimed by this source review.

## Shared composer evidence update

At Core HEAD `f47ed43f64ec43381e4cf6beac0461b063e7b7e2` with the local
FG-04 change recorded in `fg04-bir-shared-composer-20261227-01`, projection
and execution call the same `ComposeProcessOp` implementation, but currently
construct separate boundaries. The same-instance or same-attempt identity join
remains an independent obligation. Compare the source-derived CPU values above
with the actual bound execution and projection, including guard, source and
image pins, IDs, backing, memory versions and retirement. HB edge predictions
remain conditional on the approved memory profile and do not determine the
CPU's 13 T-states.

The queue entries `fg03-step-shared-bir-20261227-01`,
`FG04-SHARED-BIR-20261227-01` and the FG-06 verifier resource collection
recheck are `NotRun` in the current `TEST_TODO.md`. They request the relevant
comparison, wrap, self-overwrite, invalid opcode, pins and serial certificate
cases. They are requests, and the independent execution result is outstanding.

## Candidate v21 and test-owner evidence · 28 December

The CPU values in the source vector remain the expected reference derived from
Actual8080 source and the stated initial state. The file pins and zero-filled
input/output image digests above are locally calculated candidates. An independent
CPU/sample qualifier must approve their provenance and expected retirement before
SEM1/SEM2 independent acceptance. The 13 T-states are the source method result.

The test-owner record `fg05-06-sem-current-test-20261227-02` reports a focused
local synthetic pass at Core HEAD `f47ed43f64ec43381e4cf6beac0461b063e7b7e2`
plus the then-local Scheduler correction. It reports three ordered reads and one
write, image SHA checks, PC+3 and 13 T-states, ushort wrap, non-STA empty
retirement refusal, and CWID024 refusal for a settable Registers mutation. Its
conditional serial candidate has issues 0/3/6/9 and retirement cycle 11 with
L=1, consumption=2, write commit=0, II=3 and zero wait. These are reported
fixture observations at that source slice. The execution record does not give
an independently approved CPU oracle or establish same-attempt C#/BIR/HWIR/RTL
equivalence. HB transfer-model execution and isolated CWID025 negative path
remain NotRun. Source [test queue](../../TEST_TODO.md).

The separate `FG-05/06 · executed Step certificate v21` request remains
`NotRun` in that queue. Its requested four-effect calendar, changed attempt,
image, PC and A, stale certificate, unsupported opcode and profile refusals
therefore have no reported v21 verdict. Do not extend the earlier synthetic
pass to that candidate. Current Core HEAD at this documentation review is
`3ad85bd6e527bfedd4b82b40ed6efbb0786c2c24`. The new HEAD and candidate
must be joined to exact source, image, intent and certificate bytes before
comparing observations. Expected HB edges 1/4/7/10 assume the separately
stated one-outstanding zero-wait HB profile and are not an observation of HB.

Next open pool is P0 SEM1/SEM2 retirement integration. Core Semantic/ProcessOp
and FG-04 own one frozen executable boundary with image/source pins, guard,
backing and ordered effects joined to retirement. CPU/sample and the
independent qualifier own approval of the source vector and reference trace.
Target/Memory owns timing and readiness bounds. The nearest checkable result is
the test-owner v21 comparison with recorded candidate and input pins, once the
owners provide that joined boundary and approved inputs.

## Step and v22 source reconciliation · 28 December

Core HEAD `3ad85bd6e527bfedd4b82b40ed6efbb0786c2c24` with local edits to
`PinnedStep.cs`, `PinnedStepSchedule.cs` and `StepMemoryBirProjection.cs`.
The current FG-03 handoff reports that normal Step now builds one ProcessOp
boundary and passes that boundary and one private image to projection and
execution. The FG-05/06 v22 handoff reports the same single-boundary design
for `EvaluateStepScheduleCandidate` and a `CheckMemoryCalendar` call before
candidate delivery. These are source-review reports. Later handoff records a
successful incremental Roslyn Release build after the earlier CS0136 blocker
was corrected. Runtime identity and equivalence remain unverified.

For the proposed zero-filled 65536-byte image at PC `0100h`, A `5Ah`, the
independent source-derived expectation remains ordered fetch `(0100,32)`,
reads `(0101,10)` and `(0102,20)`, store `(2010,5A)`, memory version 0 to 1,
PC `0103h`, A `5Ah` and return `13` T-states. The input image raw SHA-256 is
`A9C979DED871CDDF30D17DC39A0408638B32CA52A0782945D46521F80FC079F3`.
The output image raw SHA-256 is
`ABCD26EF4937EC5EB5AE0196BA42412E55E2BE844A5C90E91C3B1D4D7EF28636`.
These are proposed local expected pins over the explicitly described bytes.
The CPU/sample owner and independent semantic qualifier must approve the input,
source provenance, expected effects and reference state before independent
acceptance. The tested synthetic trace on earlier `f47ed43f` remains limited to
its recorded inputs and does not establish a v22 result.

Conditional on one outstanding memory request, no stalls, L=1, II=3, read
transfer latency 2, write commit latency 0 and one-cycle address/PC units,
the separate schedule expectation is issues 0/3/6/9 and retirement cycle 11.
Target/Memory and Architecture must approve the actual timing and FU inputs.
The `FG-05/06 v22` and `fg03-step-frozen-boundary-20261228-02` requests in
`TEST_TODO.md` are NotRun. A refusal observation must retain the failing stage
and available attempt/input identity, with no retirement reported for a rejected
Step. Do not infer a runtime no-effect result solely from source checks.

Next open pool remains P0 SEM1/SEM2 retirement integration. Core
Semantic/ProcessOp and FG-04 own the frozen boundary and effect join. CPU/sample
and the independent qualifier own the approved oracle. Target/Memory and
Scheduling own timing, FU and port contracts. The nearest checkable result is
the test-owner v22/frozen-boundary comparison using exact working-tree source,
image and attempt pins after those inputs are joined. [Queue](../../TEST_TODO.md)

## v23 independent oracle reconciliation · 28 December

Core HEAD `3ad85bd6e527bfedd4b82b40ed6efbb0786c2c24` with local candidate
edits. The local `PinnedStepSchedule.cs` raw SHA-256 at this review is
`D60FE1F4C2E1FFDB0431FA3E480C2AA6B06ADF333875A32536693C9A6DFB59D9`.
The FG-05/06 v23 handoff reports a structural mapping check from the same
executable boundary to the schedule aliases, including low/high reads, store,
PC selector, byte extensions, shift-by-eight, OR and truncation. Canonical
boundary bytes are bound into the candidate intent. FG-05's separate
`MapSharedAddress` reader has its own integration status. The v23 structural
check does not establish independent target timing approval, complete type
coverage, runtime equivalence or an independent semantic verdict.

The five Actual8080 working-file hashes in the source pin table were re-read
for this review and still match. Their provenance is the local Studio sample,
including raw line endings, at the checkout state. CPU/sample owner must approve
the exact source and input image for this attempt. Independent semantic qualifier
must approve the expected ordered effects and architectural retirement. The
zero-filled image and its input/output SHA values remain the reproducible
proposed reference described above, with fetch `0100:32`, operand reads
`0101:10`, `0102:20`, store `2010:5A`, `PC=0103`, A unchanged and return 13.
The conditional HB L=1 schedule and retirement cycle 11 depend on independently
approved target and FU profiles, separate from CPU source semantics.

The latest queue still records the v23 mutation request, v22 check and frozen
Step boundary request as NotRun. The earlier `fg05-06-sem-current-test-20261227-02`
synthetic pass applies to its recorded `f47ed43f` slice and does not establish
v23 acceptance. `FG-05-SHARED-ADDRESS-20261228-03` is separately NotRun. No
new test or HB transfer observation was found in the reviewed queue.

Next open pool is P0 SEM1/SEM2 retirement integration. Core Semantic,
ProcessOp, FG-04 and Scheduling own the single-boundary provenance and verified
BIR-to-schedule join. CPU/sample and independent qualifier own oracle approval;
Target/Memory and Architecture own timing, port and aggregate FU approval.
The closest checkable result is the queued v23 mutation and frozen-boundary
comparison on exact source, image, intent and attempt pins, with a recorded
trace and refusal result.

## v24 source and evidence reconciliation · 28 December

Core HEAD `1231a9d9d8a7b660baa5910cd7119db7cd821743`, local source
`PinnedStepSchedule.cs` SHA-256
`6E71CD127A61AAC8A55A6F23498C5458B8D093F5EE8A2041E5C7940512B3EDFA`
at this documentation review. The FG-05/06 v24 handoff reports that the
candidate calls `MapSharedAddress` on the same boundary, compares its BIR SHA
with canonical encoding, checks local effect aliases and the PC selector, and
binds the serialized SSA mapping digest to attempt digest v2. These are reported
source/build observations. They leave independent expected intent, target
approval, aggregate FU implementation, runtime and equivalence outstanding.

The local Actual8080 working files were rehashed and all five match the source
pin table above. A fresh calculation over the explicitly described 65536-byte
zero-filled image produced input SHA-256
`A9C979DED871CDDF30D17DC39A0408638B32CA52A0782945D46521F80FC079F3`
and, after setting address `2010h` to `5Ah`, output SHA-256
`ABCD26EF4937EC5EB5AE0196BA42412E55E2BE844A5C90E91C3B1D4D7EF28636`.
The source-derived proposal is fetch `0100:32`, reads `0101:10` then `0102:20`,
write `2010:5A`, PC `0103h`, unchanged A and return 13 T-states. CPU/sample
owner and an independent semantic qualifier must approve the exact source,
image, state and expected retirement before these pins serve as an approved
independent oracle. The separate HB L=1/II=3 timing remains conditional on
Target/Memory approval.

The test-owner synthetic pass recorded at `f47ed43f` covers its own source slice.
The reviewed queue lists `FG-05/06 v24`, `FG-05-SHARED-ADDRESS-20261228-04`,
`FG04-V23-EFFECT-GUARD-20261228-01` and the frozen-Step request as NotRun.
No v24 runtime result or approved same-attempt C#/BIR/HWIR/RTL equivalence is
reported there. The HB edge/stall request also remains NotRun.

Next open pool is P0 SEM1/SEM2 retirement integration. Core Semantic,
ProcessOp, FG-04 and Scheduling own the same-attempt boundary and mapping.
CPU/sample and independent qualifier own oracle approval. Target/Memory and
Architecture own approved latency, ports and aggregate FU behavior. The nearest
checkable result is the queued v24 test-owner comparison with exact input,
source, attempt, mapping and intent pins once those inputs are joined. [Queue](../../TEST_TODO.md)

## Intermediate test-owner update and v25 · 28 December

The active test chat reported an intermediate targeted pass at Core HEAD
`3ad85bd6e527bfedd4b82b40ed6efbb0786c2c24` using its then-current local test
and candidate edits. Its commentary reports projection/retirement parity,
SSA address-chain checks, refusal for a modified shift constant, changed
digests for changed attempt/A/image/PC, and invalid-opcode refusal. A wrong STA
receiver was refused by `ProcessOpSourceBinding` before CWID025, so isolated
CWID025 coverage remains open. This is a preliminary test-owner report from an
active run. Exact final source and fixture hashes, commands, inputs, coverage
and status must be taken from its completed queue/handoff entry. The current
`FG-05/06 v25` queue item still says NotRun. Do not assign the intermediate
pass to all v25 mutations or target acceptance.

The source-derived proposal above remains fetch `0100:32`, operand reads
`0101:10`, `0102:20`, store `2010:5A`, PC `0103h`, unchanged A and 13
T-states. Its described raw input and output image SHA-256 values remain
`A9C979DED871CDDF30D17DC39A0408638B32CA52A0782945D46521F80FC079F3`
and `ABCD26EF4937EC5EB5AE0196BA42412E55E2BE844A5C90E91C3B1D4D7EF28636`.
These are proposed expected values from the pinned local Actual8080 sample,
not an approved independent oracle. CPU/sample owner and independent semantic
qualifier must approve source provenance, initial image/state and retirement.
The conditional HB L=1/II=3 timing needs separate Target/Memory approval.

The v25 handoff reports same-boundary effect-alias checks and an attempt digest
v2 binding canonical BIR bytes and a serialized mapping hash. Its calendar check
receives the producer's own intent. Independent Host expected context and a
versioned reader-first schema remain external inputs; source-effect identity
and region are not explicitly included in that mapping hash. Source review and
an intermediate synthetic pass do not establish C#/BIR/HWIR/RTL equivalence.

Next open pool is P0 SEM1/SEM2 retirement integration. Core Semantic/FG-04 and
Scheduling own a versioned same-attempt boundary/effect mapping and independent
expected-intent join. CPU/sample and independent qualifier own the approved
retirement reference; Host owns original context/custody and Target/Memory and
Architecture own timing, port and FU approval. Nearest checkable result is the
test owner's completed, pinned targeted report and v25 comparison against an
independently held context. [Queue](../../TEST_TODO.md)

## Final targeted replay and oracle approval input · 28 December

The test owner completed `test-sem1-sem2-66026e1-20261228-01` at Core
`66026e17ac1e0ed0f491feb54207eff62711ebeb`. The reported focused fixture passed
with local candidate behavior for the normal 32h trace, wrap and non-STA
refusal, CWID024 settable-Registers refusal, local FU bindings and SSA mapping,
changed-shift refusal, candidate/direct effect equality, and synthetic serial
issues 0/3/6/9 with retirement cycle 11. Changed intent, attempt, A, image,
PC, capacity, wait and opcode were refused or changed a digest as asserted.
The report says CWID025 was not reached directly, independent BIR/intent and
CPU/target approvals were absent, and HB transfer execution was NotRun. The
full command, inputs and graph limits are recorded in [the test queue](../../TEST_TODO.md).
This supersedes the earlier intermediate report for the stated fixture scope.

The following approval package is proposed for CPU/sample owner and independent
semantic qualifier. Each must independently review the raw source and image
bytes, attach identity and provenance of its decision, and explicitly approve
or reject the listed scope. A local candidate fixture or producer-generated
digest does not supply that approval.

| Item | Exact proposed input or expected observation |
|---|---|
| Source | Actual8080 Cpu.cs, Ops.cs, Registers.cs, Memory.cs and Utils.cs with the raw SHA-256 values in the source pin table above, selected `Cpu.Step(Memory)` and its `ProcessOp` and `STA` call path |
| Initial state | PC `0100h`, A `5Ah`, IsHalted false, interrupts disabled, empty interrupt queue and interrupt-enable delay zero. Freeze all remaining CPU/flag/bus state and record its exact values |
| Image v0 | 65536 bytes, zero except `0100=32`, `0101=10`, `0102=20`; raw SHA-256 `A9C979DED871CDDF30D17DC39A0408638B32CA52A0782945D46521F80FC079F3` |
| Expected trace | Ordered read `(0100,32)`, read `(0101,10)`, read `(0102,20)`, write `(2010,5A)` on the same backing, with the write advancing memory version 0 to 1 |
| Retirement | PC `0103h`, A and other state unchanged for the stated normal path, one retirement and returned 13 T-states. Output differs from v0 only at `2010h`; raw SHA-256 `ABCD26EF4937EC5EB5AE0196BA42412E55E2BE844A5C90E91C3B1D4D7EF28636` |
| Correlation | Original invocation/attempt and independent request, source inventory, image length/SHA, semantic profile and toolchain pins, held by Host. Record source spans and selected symbols with the expected observations |
| Scope and decisions | Owner-approved reset/interrupt/halt assumptions and refusal observations for this attempt. Separate wrap and self-overwrite inputs and expected image/trace pins are required before approving those scenarios |

The L=1, II=3 schedule and edge sequence remain a conditional memory profile.
Target/Memory and Architecture must approve target, port, latency, ready/wait,
reset/cancel and FU assumptions independently. Core Semantic/FG-04 and
Scheduling must supply and join canonical same-attempt BIR, mapping and an
independently held expected intent. No C#/BIR/HWIR/RTL equivalence or external
reader acceptance follows from the targeted replay.

Next open pool is P0 SEM1/SEM2 retirement integration. The nearest checkable
result is the CPU/sample owner's and independent qualifier's explicit decision
on the package above, followed by a test-owner comparison against the same
pinned attempt and separately approved target inputs.

FG-02 admission recheck `fg02-admission-recheck-20261228-02` remains IntegrationPending. The executor and scheduling reader reject extra version identities for the selected region; FG-04 projector policy requires owner agreement. The targeted local candidate Pass at Core 66026e17 predates the ProcessOp version-count edit. Independent oracle and target pins remain outstanding.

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
address. These ordered observations remain expected values, and the reported
synthetic wrap check does not constitute owner approval or a same-attempt
C#/BIR/HWIR/RTL verdict. Existing wrap and self-overwrite requests remain in
[TEST_TODO.md](../../TEST_TODO.md).

FG-02 `fg02-version-final-20261228-01`: executor, FG-04 projector and mapper now statically agree on exactly two version identities for the selected memory region. Isolated CWID025 and local candidate fixture passed at Core 66026e17 per test-owner handoff. Full mutation matrix, independent oracle and target qualification remain NotRun.

### Approval package status for wrap and self-overwrite

The four full-image hashes above were recomputed at Core HEAD
`66026e17ac1e0ed0f491feb54207eff62711ebeb` and match the listed values.
The local sample's `Registers.ReadImmediate`, `Memory.ReadAddress` and
`Ops.STA` bodies support the proposed byte order, address wrapping and store
after both reads. The PC increment expectation is conditional on the pinned
compilation using unchecked overflow semantics. The approvers must confirm that
compiler setting and the five raw source pins in the source table.

For each vector, the CPU/sample owner should approve the exact 65536-byte input,
initial PC/A and interrupt/halt/delay state, complete remaining state snapshot,
ordered read/write trace, final PC and memory image digest, plus the 13 T-state
return. The independent semantic qualifier should separately review those
bytes and expected effects, identify its reference and sign or otherwise record
its scoped decision under the applicable evidence policy. Host must bind the
approved material to the original attempt and source/image pins. No approval
or same-attempt C#/BIR/HWIR/RTL equivalence is present in the reviewed records.

Test-owner `test-sem1-sem2-66026e1-20261228-01` reports a synthetic wrap
assertion at its recorded inputs and candidate revision. It does not record
approval of these exact two proposed image hashes. The later isolated CWID025
fixture passed within its own source/fixture scope. The current wrap,
self-overwrite, cancellation and three-reader mutation requests remain open
in the queue; preserve their individual statuses and do not infer coverage from
another fixture. Target/Memory must separately decide reset/cancel and timing.

Next open pool remains P0 SEM1/SEM2 retirement integration. Core Semantic,
FG-04 and Scheduling own the same-attempt boundary and mapping. CPU/sample and
independent qualifier own the approval above. The nearest checkable result is
an explicit approval or correction of these exact images and traces, followed by
a test-owner comparison under the pinned compiler settings. [Queue](../../TEST_TODO.md)

FG-02 `fg02-admission-matrix-20261228-03`: current three-reader version and conditional/hold checks are aligned for the selected region. Isolated CWID025/local candidate Pass remains scoped to the test-owner fixture. Full negative matrix and independent oracle remain NotRun.

### Overflow source and captured compiler input

The sample explicitly uses `unchecked((ushort)(ProgramCounter + 1))` in
`Registers.ReadImmediate` and `unchecked((ushort)(startLoc + 1))` for the
second byte in `Memory.ReadAddress`. `Ops.STA` uses the compound assignment
`ProgramCounter += 3` without a local `unchecked` expression. Its wrap from
`FFFEh` to `0001h` therefore requires an unchecked arithmetic compilation
context; the explicit operand-address casts alone do not pin that context.

The local sample project `source/emu8080.Core/emu8080.Core.csproj`, raw SHA-256
`88CA3E5AC5D4B53B55305E3D1A368E32B5A0F55A0AA42BE834419351470B31E6`,
does not itself set `CheckForOverflowUnderflow`. One existing local compiler
response at `samples/Actual8080/CW-Local8080/04f280bbca9545a8b97113f1e59d339a/temp/cw-c421d8153ad7405490eb4d9a57ced6a7.rsp`
has 23592 bytes, raw SHA-256
`7A4580AF2E82FD1B7CF5B3607A35259EF1D67848862CEEA92538D0B1A5AE0723`,
and contains one `/checked-` token. This is an available historical compiler
input observation, with no established join to the target attempt, final Csc
consumption, source inventory or approved compiler. It does not independently
pin the overflow mode of a future comparison. No value is inferred for an
unmatched attempt.

For approval of the two proposed images and traces, CPU/sample owner and
independent qualifier must bind the exact raw source/project bytes, ordered
compiler response or equivalent compilation options including overflow mode,
compiler/toolchain pins and original attempt. Approve the listed wrap result
only for an unchecked STA PC update. If the bound compilation is checked,
request an independently observed exception/effect trace and specify the
failure boundary before making a retirement claim. The output image and PC
for a successful unchecked call remain as recorded above. The existing synthetic
wrap pass does not prove which compiler response a separate production attempt
consumed. Host/capture owns the same-attempt compiler-input binding.

FG-02 `fg02-admission-refresh-20261228-04`: executor and FG-04 source checks align on selected-region versions and unguarded/hold-free effects. The mutation pass was interrupted by a limit and has no result. Runtime equivalence against an independent oracle remains NotRun.

Overflow input recheck at Core `66026e17ac1e0ed0f491feb54207eff62711ebeb`
confirmed the historical response length, raw SHA and single `/checked-` token,
and the project raw SHA above. This is a byte-level recheck of the same files;
no additional attempt correlation or compiler-consumption evidence was found.
The wrap and self-overwrite inputs and expected output hashes remain proposed
for CPU/sample and independent qualifier approval. Self-overwrite starts at
`0100h`, so its `PC+3` does not overflow in either arithmetic context. The
explicit `unchecked` operand casts apply in both cases.

Next open pool remains P0 SEM1/SEM2 retirement integration. Host/capture owns
the original same-attempt response/options and source/toolchain binding;
CPU/sample and independent qualifier own approval of both complete images and
traces. The closest checkable result is an independently pinned compiler input
for that attempt plus explicit approval or correction of the expected trace.
The targeted synthetic wrap pass remains scoped to its recorded fixture.

FG-02 `fg02-mutation-review-20261228-01`: test-owner focused mutation pass at Core 66026e17 covers fetch guard/hold, extra version, wrong mem_v1 and opcode constant. Remaining individual effect/guard/version and atomicity cases remain NotRun against current HEAD 5ed4a84.

### Same-attempt provenance recheck

At Core `5ed4a84d06cde459eebcbb71c4ab2f02ca0ae3ef`, an exact-string search
of the Core/HB handoff and `TEST_TODO.md` found no reference to either the
historical response SHA `7A4580AF2E82FD1B7CF5B3607A35259EF1D67848862CEEA92538D0B1A5AE0723`
or its containing attempt-directory identifier. This search does not establish
absence outside those records. The response remains an uncorrelated local
artifact, and the bound compiler overflow setting remains an owner input.

The test-owner report `test-sem1-sem2-66026e1-20261228-01` records a synthetic
wrap assertion at its own fixture inputs, without establishing this response as
the compiler input. The reviewed queue retains wrap/self-overwrite and admission
mutation requests; `fg02-admission-mutation-66026e1-20261228-01` separately
reports a focused consumer mutation pass, with full mutation matrix and external
expected context outstanding. Neither result approves the proposed wrap or
self-overwrite image pins. CPU/sample and independent qualifier must approve
those complete bytes, compiler mode and expected trace. Host/capture must join
the original response, compiler and source inventory to the same attempt.

Next open pool remains P0 SEM1/SEM2 retirement integration. Core Semantic,
FG-04 and Scheduling own boundary/mapping, Host/capture owns the compiler-input
and attempt join, and CPU/sample plus independent qualifier own the oracle.
Nearest checkable result is an independently pinned, same-attempt response or
compiler-options receipt establishing the overflow mode, followed by explicit
approval of the proposed images and traces. [Queue](../../TEST_TODO.md)

### FG-02 prepared-boundary admission recheck · `fg02-processop-final-admission-review-20261228-02`

Source review at Core `5ed4a84d06cde459eebcbb71c4ab2f02ca0ae3ef` found no confirmed `PinnedProcessOp` defect. Executor admission checks the four ordered effects, guards, read holds, exact selected-region version identities and PC fetch binding; it constructs a new image privately and publishes only after the outer cancellation check. A write hold is not representable in `BehavioralMemoryWriteOperation` (it exposes a guard but no hold field). This is source review, not a fresh mutation pass or an independent atomicity test. The complete negative matrix and independent retirement oracle remain NotRun; exact cases are queued in `TEST_TODO.md` under the same ID.

### Compiler-option and owner-input recheck

Read-only recheck at Core `5ed4a84d06cde459eebcbb71c4ab2f02ca0ae3ef` found
the same five source-file SHA-256 values and the same project SHA-256 listed
above. The historical `.rsp` still has length 23,592 bytes, SHA-256
`7A4580AF2E82FD1B7CF5B3607A35259EF1D67848862CEEA92538D0B1A5AE0723`, and
one whitespace-delimited `/checked-` token. No new artifact or provenance
link was found in the reviewed owner records. This is a repeat observation of
that local file, not a second compilation and not evidence that the file was
consumed by the target sample build. `/checked-` only describes the option
spelled in that artifact; without attempt/compiler identity and consumption
evidence it does not bind the overflow context for the proposed vector.

The source trace remains: `STA` reads the immediate address, writes A to that
address, advances PC by three, and returns 13; only the PC compound assignment
needs the compile context at `FFFEh`. The successful wrap vector is therefore
conditional on unchecked PC addition. The self-overwrite vector starts at
`0100h`; its PC advance does not overflow. These are source-derived candidate
effects, not independent CPU/sample approval. The test-owner report remains a
synthetic local-candidate pass at Core `66026e17ac1e0ed0f491feb54207eff62711ebeb`
and does not approve the current proposed image pins.

Open input for Host/capture: provide the original attempt ID and exact
compiler/toolchain identity, the same-attempt ordered response or equivalent
effective options (including checked arithmetic), and the source/project
inventory joined to that attempt. CPU/sample owner and the independent
qualifier then need to approve or correct the exact input/output image hashes,
ordered fetch/operand/store effects, final PC and 13-T-state source return;
for checked arithmetic they must instead provide an independently observed
exception/effect trace and define whether any effects precede failure. Until
those owner inputs arrive, the vectors remain Proposed, the wrap result is
conditional, and no retirement-equivalence claim follows.

### Compact owner decision package

All images are exactly 65,536 bytes, zero except the listed offsets; SHA-256
is over the complete raw image in address order. Initial A is `5A`, halt and
interrupt enable are false, interrupt queue empty and delay zero. The owner
must also pin the complete remaining CPU state and memory/CPU identity.

| Candidate | Initial PC and nonzero input bytes | Ordered source-derived effects | Final PC / source return |
| --- | --- | --- | --- |
| Wrap, unchecked PC update | `FFFE`; `FFFE:32 FFFF:10 0000:20` | read `FFFE:32`, `FFFF:10`, `0000:20`; write `2010:5A` | `0001` / 13 T-states |
| Self-overwrite | `0100`; `0100:32 0101:01 0102:01` | read `0100:32`, `0101:01`, `0102:01`; write `0101:5A` | `0103` / 13 T-states |

| Candidate | Input SHA-256 | Expected output SHA-256 |
| --- | --- | --- |
| Wrap | `9E93C711F9B019741ECCDABD29D3D26340FED1C4CB303B62B05A1B5E8C3F63D5` | `1C16344ACBDA0230A3F7EB12E0C8748FA909046AC564CBA627EBBB4422369C82` |
| Self-overwrite | `C78C49340143C702E0227AD6955C3A534E2B36E884FDB66E2AAA5EB07F0AFC6E` | `F33C058552859075E832C3640A9E8BE37E10AD9B068829F368AB0B16015A2AD4` |

In both successful candidates A is unchanged and the output image differs
only at the listed write address. Recomputed image hashes and sample source
pins at Core `5ed4a84d06cde459eebcbb71c4ab2f02ca0ae3ef` match the earlier
tables. These calculations are proposed inputs for review, not owner approval.
The source pins, project pin, uncorrelated response artifact and prior synthetic
test scope are recorded above. Host/capture must supply the original attempt,
effective compiler options and consumed source/toolchain closure; CPU/sample
and the independent qualifier must approve or correct the complete state,
images and trace. Checked wrap requires a separately established failure trace.
P0 SEM1/SEM2 retirement integration remains blocked on these inputs; the next
checkable result is the same-attempt receipt and scoped owner decision.

### FFFF wrap and operand self-overwrite · proposed

For `fg03-step-cancel-guard-20261228-03`, take a 65,536-byte zero image
except `FFFF:32`, PC=`FFFF`, A=`5A`, interrupt disabled and pending false,
halt false and delay zero; the remaining CPU state and object identity still
need owner pins. Raw input SHA-256 is
`50789D4146908C029502AA3DD8B61D76D325D2791EBC8D27C577DEF9C9B9C07A`.
The source-derived expected order is fetch `FFFF:32`, operand reads `0000:00`
and `0001:00`, then store `0000:5A`. Under unchecked STA PC addition the
result is PC=`0002`, A unchanged, return 13 T-states, and output image SHA-256
`8F81A4DBAF148973A41D5ED846BF55CBF01F6F6672680539A29719D8CC933501`.
The input image stays unchanged for the proposed immutable Core boundary. The
operand address casts are explicitly unchecked in the sample; STA's `PC += 3`
is not. Checked compilation requires a separately established failure/effect
trace and does not justify the successful retirement above. The historical
response `/checked-` has no verified same-attempt Csc consumption link.

The five source hashes above were recomputed at Studio HEAD
`916fbad059c80e737923096995f40cea7a0db149` and match; full image hashes above
were recomputed at Core `5ed4a84d06cde459eebcbb71c4ab2f02ca0ae3ef`.
CPU/sample and independent qualifier must approve or correct this trace, state
and hashes, with Host/capture providing same-attempt compiler and source pins.
The test-owner report `fg04-hb-edge-stall-20261228-03` now reports Pass for an
isolated local HB model harness, including latency/stalls and one write commit;
it is not execution of this CPU vector or approval of target timing. Reset and
cancel are outside that model API; the owner review says the report does not
explicitly assert the `0/3/6/9` issue offsets. A subsequent read-only recheck
recomputed both FFFF image hashes and the five source hashes and project hash
above, with matching values. The FFFF vector and independent oracle remain
NotRun/Proposed; P0 SEM1/SEM2 retirement integration remains blocked on the
owner inputs and the test-owner comparison of the pinned attempt.

Latest queue and provenance review at Core `5ed4a84d06cde459eebcbb71c4ab2f02ca0ae3ef`:
the FG-03 queue now independently records the same two image hashes and asks
the test owner to record the compilation mode and actual refusal or diagnostic.
It still marks this vector NotRun and its trace unapproved. FG-03's later source
review reports staged writes and null retirement on supported refusal paths;
that is a review of the Core candidate, not an observed CPU execution or
approval of the expected trace. Cancellation after the final check can race
publication. The image hashes were recomputed here and match the queue.

An exact search of both handoffs and the queue for the historical response SHA,
response filename and containing directory ID found no match. The local response
was rehashed at 23,592 bytes with the same SHA and one `/checked-` token; this
does not identify the compiler invocation that consumed it. Host/capture must
provide same-attempt effective options and source/toolchain custody, and the
CPU/sample owner and independent qualifier must approve or correct this vector.
Until then unchecked retirement remains conditional and oracle status Proposed.

### Required receipt pins for approval

The approval packet must carry one immutable receipt for the same invocation:
original request and attempt ID, source repository/commit/worktree digest,
exact paths and raw SHA-256 for `Cpu.cs`, `Ops.cs`, `Registers.cs`, `Memory.cs`,
`Utils.cs` and `emu8080.Core.csproj`, compiler executable path/version/SHA,
SDK/MSBuild/RID and target framework, complete ordered Csc argv or response
file bytes plus response-file length/SHA, effective `/checked` or `/checked-`
setting, and the consumed source/toolchain closure. It must also pin the full
initial CPU state, the complete 65,536-byte input image and SHA, output image
and SHA, ordered effects, exception or refusal boundary if checked arithmetic
is active, and the owner/qualifier verdict bound to that receipt. The historical
response SHA and `/checked-` token alone satisfy none of the same-attempt or
consumption joins. These requirements are inputs for approval; they do not
raise the vector above Proposed.

### Core acceptance-pin update

The latest Core acceptance record is `2f14f53e0091f0810e4180ce6d63246ee453ff4d`.
It repeats the FFFF candidate inputs: PC=`FFFF`, A=`5A`, interrupts disabled,
halted false and delay zero; reads `FFFF:32`, `0000:00`, `0001:00`; deferred
write `0000:5A`; unchanged caller image; and null retirement on refusal or
cancellation before assignment. The record reports no `PinnedStep.cs` defect,
but keeps PC=`0002` conditional on unchecked overflow and requires independent
CPU/sample approval. This is a source/acceptance pin update, not execution
evidence or an oracle verdict. The existing image hashes and receipt pin list
remain the required approval package.

### First semantic-reader acceptance input · STA `2010h`

The first reader comparison uses the source-derived normal vector: a complete
zero-filled 65,536-byte image with `0100:32`, `0101:10`, `0102:20`, PC=`0100`,
A=`5A`, interrupts disabled, halted false, empty pending queue and delay zero.
Its input image SHA-256 is
`A9C979DED871CDDF30D17DC39A0408638B32CA52A0782945D46521F80FC079F3`; the
proposed output image SHA-256 after `2010:5A` is
`ABCD26EF4937EC5EB5AE0196BA42412E55E2BE844A5C90E91C3B1D4D7EF28636`.
Expected ordered effects are fetch `0100:32`, operand reads `0101:10` and
`0102:20`, store `2010:5A`, final PC=`0103`, A unchanged and 13 T-states.

Reader admission must bind the same attempt and exact source/worktree pins for
Step, ProcessOp, STA and Memory; the complete source inventory and image
length/SHA; boundary codec ID/version/length/raw SHA; mapping artifact ID,
length/raw SHA and digest; source and target effect IDs; backing/region identity;
and the expected-context lease and custody. The local synthetic SEM1/SEM2 pass
and source review provide candidate evidence only. They do not provide
independent BIR/mapping bytes, Host expected context, target timing, or
same-attempt C#/BIR/HWIR/RTL equivalence. Missing joins, stale pins, altered
image, wrong opcode/order, unsupported alias or cancellation before retirement
must refuse with no published retirement. The semantic-reader comparison and
CPU oracle therefore remain NotRun/Proposed until those pins and an independent
qualifier verdict arrive.

### Documentation syntax status

The current working-tree document passes `git diff --check`; Git reports only
its normal LF-to-CRLF working-copy warning. This checks documentation syntax
only and does not validate CPU behavior, compiler mode, image semantics,
same-attempt provenance or independent oracle approval. The hashes and receipt
requirements remain unchanged and the oracle remains Proposed.

The latest first-reader projection review is Core
`3a4a072abf2baed3135304d4b9c4a7eeff52d0a5`. It confirms that `StepRetirement`
already exposes `NextPc`, `Cycles`, immutable `NextMemory`, ordered reads, one
write and memory effects from one boundary. The normal candidate remains
`PC=0103` with 13 T-states, while refusal has no retirement. This is
SourceReviewed / NotRun API evidence. It does not add independent BIR or
effect-map bytes, Host attempt custody, target memory timing or CPU oracle
approval. The STA images, four effects and required pins above remain the
acceptance tuple.

The current producer and facade contract is recorded at Core
`4fa89154dca9f78d023a32f659d4f21845808c21` and the first-reader review at
`3a4a072abf2baed3135304d4b9c4a7eeff52d0a5`. `TryProduceProcessOpReaderResult`
returns typed success or bounded refusal. Success carries the frozen image SHA,
four ordered effects, the `0x32` guard identifiers, `mem_v0` and `mem_v1`, next
state and retirement data. The typed in-process semantic facade validates image,
boundary, region/backing, source and effect-map hashes, four aliases and order,
source spans, and mapped SSA IDs. It returns the admitted projection without
changing memory or enabling writer behavior. These are source-level contract
pins. Tests and runtime qualification remain NotRun. Host custody, lease
revalidation, Deployment closure and external codec transport remain absent,
so the independent oracle stays Proposed.

The facade type names are `StepMemorySemanticReaderPins`,
`StepMemorySemanticReaderResult` and `ReadSemanticStepMemory`. Their presence
records the typed in-process contract only. Runtime execution and independent
CPU qualification remain NotRun.

The current fixture gives the first concrete semantic-reader refusal. It
returns `Effect source digest is not pinned to the source artifact.` The typed
producer also returns bounded refusal with null success for a changed opcode.
The reader must refuse a missing `CanonicalBirSha256` because the producer has
no approved canonical BIR encoder input. `BoundaryIdentity` covers the frozen
image and effect envelope, while the source digest, raw effect-map digest and
canonical BIR digest remain separate domains. These refusal observations come
from synthetic fixture inputs. They do not establish an independent CPU oracle
or Host same-attempt custody.

### Digest domains and current acceptance boundary

The current Core rule defines `SourceSha256` as SHA-256 over the exact captured
source bytes. The only permitted preprocessing removes one initial UTF-8 BOM
before strict UTF-8 decoding. `SourceText` must equal the resulting decoded
text, and effect origins use the same raw source SHA. `BoundaryIdentity` remains
the image and canonical effect envelope identity. Raw effect-map SHA covers the
bounded effect-map bytes. `CanonicalBirSha256` covers only explicitly supplied
approved canonical BIR bytes. The reader must refuse success when canonical BIR
bytes or their approved SHA are absent. These domains must remain distinct.

The current typed producer accepts the normal STA candidate with four effects,
`PC=0103` and 13 T-states. A changed opcode returns bounded refusal with null
success. A synthetic reader attempt with an unpinned source digest returned
`Effect source digest is not pinned to the source artifact.` These are the
current acceptance and refusal boundaries. Runtime qualification and the
independent CPU oracle remain NotRun.

The next oracle input is one pinned STA receipt containing the complete
`0100:32 0101:10 0102:20` image, A=`5A`, input and output image SHA-256, the
four ordered effects, `PC=0103`, 13 T-states, exact source bytes and BOM policy,
raw effect-map bytes and SHA, approved canonical BIR bytes and SHA, and the
same-attempt Host lease and custody fields. The qualifier must compare those
values with the independent CPU trace before any acceptance status changes.

The current records contain no independent same-attempt bundle for this tuple.
The required receipt must include attempt and invocation IDs, exact captured
source bytes and BOM policy, complete image and image SHA, four ordered effects,
boundary and mapping bytes with hashes, raw effect-map bytes with hash, approved
canonical BIR bytes with hash, compiler and source pins, and Host lease, custody
and revalidation fields. Missing or mismatched source, image, effect-map or BIR
pins produce bounded refusal with null success. CPU oracle status remains
NotRun.

The latest Core gate adds an explicit relation between two domains. The reader
refuses when `CanonicalBirSha256` is absent or differs from the independently
pinned `BoundarySha256`. `BoundaryIdentity` and the frozen image SHA remain
required inputs. `BoundarySha256` identifies the approved boundary bytes,
`CanonicalBirSha256` identifies explicitly supplied canonical BIR bytes,
`SourceSha256` identifies exact captured source bytes, and `EffectMapSha256`
identifies raw effect-map bytes. None of these hashes substitutes for another.
The legacy producer path with empty canonical BIR bytes remains a bounded
refusal with null success. This is a contract boundary and remains NotRun for
runtime and independent CPU qualification.

The current Core pin record carries `CanonicalBirSha256` as a separate field
beside `BoundarySha256`. The reader rejects missing or malformed canonical pins,
producer success with an absent or different canonical BIR SHA, and a mapping
whose boundary SHA differs from the pinned boundary. These paths return bounded
refusal with no success payload. The STA effects and image hashes remain
source-derived expectations. Runtime success and independent CPU qualification
remain unestablished.

### One-BIR helper evidence boundary

Source review of the current helper shows which fields the local contract can
produce when its inputs are supplied. It constructs four ordered effects for
fetch, low-byte read, high-byte read and accumulator store. It carries the
frozen image SHA, boundary identity, memory versions `mem_v0` and `mem_v1`,
next PC, cycle count and the canonical BIR SHA computed from explicitly passed
bytes. The overload without canonical BIR bytes returns bounded refusal.

These source-level fields do not prove an independent CPU result, compiler
consumption, Host custody, lease revalidation, target timing or a same-attempt
BIR receipt. Those items remain NotRun. The next checkable oracle input is the
normal pinned STA receipt already listed above, with approved canonical BIR
bytes and all raw digest domains joined to one attempt.

The current queue adds a split-pin call-site review. Producer
`CanonicalBirSha256` must equal `StepMemorySemanticReaderPins.CanonicalBirSha256`,
while `BoundarySha256` remains the separate envelope digest. Missing canonical
bytes or a mismatch must leave `Success` null. The normal checks for `PC=0103`,
13 T-states, three reads, one write and immutable next memory remain queued as
NotRun. This source-level refusal contract does not establish runtime success
or an independent CPU oracle.

The new `SemanticBirAdmission` helper provides a source-level accepted
projection boundary. It requires canonical BIR, captured source and raw
effect-map bytes, rehashes each independently, compares each SHA with its own
pin, invokes the typed ProcessOp producer and then the success-aware semantic
reader. Any non-cancellation failure returns bounded refusal. The helper does
not perform STA identity admission, writer activation, scheduling or runtime
retirement. Its accepted projection therefore remains source evidence only.

### FG-02 ProcessOp context input contract · `fg02-processop-context-contract-20261229-01`

Core HEAD `4fa89154dca9f78d023a32f659d4f21845808c21`. The next producer/reader turn must use these files and owners.

- [PinnedProcessOp.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedProcessOp.cs) owns `TryProduceProcessOpReaderResult`. Exact `canonicalBirBytes` are hashed into `CanonicalBirSha256`. `expectedCanonicalBirSha256` is checked independently. `BoundaryIdentity` is the frozen-image/effect envelope hash. Empty bytes and mismatches return bounded refusal with no Success.
- [SemanticBirAdmission.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs) computes canonical, source and effect-map hashes independently and passes the same canonical bytes and computed SHA to ProcessOp.
- [StepMemoryBirProjection.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/StepMemoryBirProjection.cs) owns reader pins. `CanonicalBirSha256`, `BoundarySha256`, `ImageSha256`, `SourceSha256` and `EffectMapSha256` are separate fields and refusal occurs for absent or mismatched values.

Required input is a same-attempt tuple containing pinned ProcessOp/STA sources, frozen image bytes and SHA, admitted boundary bytes and SHA, canonical BIR bytes and SHA, source bytes and SHA, effect-map bytes and SHA, PC/accumulator, identity admission context and Host custody. The nearest checkable result is one valid typed Success plus refusal for missing bytes, null pins, mismatched digest and failed identity admission. Status remains Proposed/NotRun. No production edit, tests or restore in this documentation turn.

For the next oracle turn, use this vector with the Core/HB transfer journal at
[handoff-core-hb.md](../RepairPlan/handoff-core-hb.md). The external receipt
must include attempt ID, invocation ID, request and snapshot hashes, exact
source bytes with BOM policy and `SourceSha256`, complete input and output
images with hashes, canonical BIR bytes with `CanonicalBirSha256`, boundary
bytes with `BoundarySha256`, raw effect-map bytes with `EffectMapSha256`, the
four ordered effects, compiler and source pins, and Host lease, custody and
revalidation fields. The local accepted projection ends at typed source data.
Runtime qualification and independent CPU oracle remain NotRun.

### Handoff package for the next oracle turn

Current Core revision is `4fa89154dca9f78d023a32f659d4f21845808c21`. The
relevant production diff is in
`C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\SemanticBirAdmission.cs`,
`PinnedProcessOp.cs`, `StepMemoryBirProjection.cs` and `StaSourceBinding.cs`.
The oracle record is this file at
`C:\Users\Yuriy\Desktop\CircuitWeave-main\docs\roadmap\CWFunctionalGapPlan\SEM1-SEM2-independent-vectors.md`.
Transfer ownership and blockers are recorded in
`C:\Users\Yuriy\Desktop\CircuitWeave-main\docs\roadmap\RepairPlan\handoff-core-hb.md`,
with Studio reader context in
`C:\Users\Yuriy\Desktop\CircuitWeave-main\docs\roadmap\RepairPlan\handoff-studio.md`.

The next receipt must bind the same attempt and invocation, exact Step,
ProcessOp, STA and Memory sources, identity admission result, PC/A and full
image, boundary bytes/SHA, canonical BIR bytes/SHA, source bytes/BOM policy/SHA,
raw effect-map bytes/SHA, four ordered effects, `mem_v0` to `mem_v1`, final PC,
cycles, refusal code where applicable, compiler and toolchain pins, and Host
lease, custody and revalidation. The accepted projection remains source-level
evidence. Runtime execution and independent CPU oracle remain NotRun.

The current helper also has an identity-bound overload. It accepts pinned
Step, ProcessOp and STA sources with PC, memory, canonical BIR, source and
effect-map artifacts. It builds the identity-bound context before artifact
admission and refuses identity or boundary construction failures with
`FG04-ADMISSION-IDENTITY`. The accepted projection remains a typed source-level
result. Host custody, lease and budget, Deployment closure, runtime execution
and independent CPU oracle remain NotRun.

### FG-02 scheduler optional consumer handoff · `fg02-scheduler-reader-consumer-20261229-02`

Core HEAD `4fa89154dca9f78d023a32f659d4f21845808c21`. The scheduler consumer is [PinnedStepSchedule.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStepSchedule.cs). It accepts optional `StepMemorySemanticReaderPins`, `ProcessOpReaderSuccess` and `SemanticBirAdmissionResult`, then refuses missing or mismatched canonical SHA before schedule, interpreter or certificate admission. [SemanticBirAdmission.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs) computes canonical, source and effect-map hashes independently and calls [PinnedProcessOp.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedProcessOp.cs) with unchanged canonical bytes and expected SHA. [StepMemoryBirProjection.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/StepMemoryBirProjection.cs) keeps `CanonicalBirSha256`, `BoundarySha256`, `ImageSha256`, `SourceSha256` and `EffectMapSha256` as separate fields.

Next caller input is one same-attempt `SemanticBirAdmissionResult` with accepted Success and Projection, matching scheduler effects, canonical/source/effect-map pins, boundary pin, frozen image, source bytes, effect-map bytes, identity admission context and Host custody. Missing or mismatched inputs must refuse before interpreter, certificate and calendar. Status Proposed/NotRun.

The current source diff adds an optional `SemanticBirAdmissionResult` input to
the scheduler consumer. When supplied, the scheduler requires `Accepted`, a
non-null projection and equality with the scheduled projection before its
existing canonical reader and address-mapping gates. Omitted input keeps
existing caller compatibility. This is a source-level fail-closed join and it
does not change timing, retirement, certificate or shared schema behavior.
The next receipt must show both omitted and supplied admission paths, with
independent canonical and boundary mismatch refusals. Runtime and independent
CPU qualification remain NotRun.

For the next handoff, the owned oracle file is `C:\Users\Yuriy\Desktop\CircuitWeave-main\docs\roadmap\CWFunctionalGapPlan\SEM1-SEM2-independent-vectors.md`. The transfer journal is `C:\Users\Yuriy\Desktop\CircuitWeave-main\docs\roadmap\RepairPlan\handoff-core-hb.md`, and the queue is `C:\Users\Yuriy\Desktop\CircuitWeave-main\docs\TEST_TODO.md`. Current Core HEAD is `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`.

The next receipt owner must provide attempt and invocation IDs, selected source symbols and raw source pins, identity admission result, PC/A and full image SHA, boundary bytes and `BoundarySha256`, canonical BIR bytes and `CanonicalBirSha256`, raw effect-map bytes and `EffectMapSha256`, source bytes and `SourceSha256`, four ordered effects, memory versions, final PC and cycles, refusal code where applicable, compiler/toolchain pins, and Host lease, custody and revalidation. The accepted projection is source-level evidence. Runtime and independent CPU oracle remain NotRun.

### FG-02 scheduler consumer recheck · `fg02-processop-scheduler-consumer-recheck-20261229-23` · SourceReviewed / Proposed / Blocked

Editor Codex `/root`. Core HEAD is `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Reviewed [PinnedProcessOp.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedProcessOp.cs), [PinnedStepSchedule.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStepSchedule.cs), [SemanticBirAdmission.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs) and [StepMemoryBirProjection.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/StepMemoryBirProjection.cs). The producer hashes the exact approved canonical BIR bytes and keeps `CanonicalBirSha256` separate from `BoundaryIdentity`. Admission independently verifies canonical, source and effect-map bytes, then the scheduler checks the canonical and source pins before semantic projection and before interpreter, certificate or calendar work. Legacy ProcessOp callers remain compatible. No confirmed producer or scheduler defect was found, so no production file changed.

The next caller must provide one same-attempt accepted `SemanticBirAdmissionResult` carrying the matching Success and Projection, all canonical/source/effect-map and boundary pins, frozen image, identity context and Host custody. Missing custody, approved target/profile and independent CPU oracle keep this transfer Blocked. Runtime, mutation and independent oracle qualification remain NotRun.

### FG-02 second-hop documentation review · `fg02-processop-mapping-blocker-recheck-20261229-24`

Core HEAD `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. ProcessOp, SemanticBirAdmission and PinnedStepSchedule preserve the exact canonical/source/effect-map flow and separate CanonicalBirSha256 from BoundaryIdentity. The mapping blocker remains owned by Cpu8080P0StaScheduleInput.cs at line 78. Build evidence is contradictory because concurrent edits and lock state prevent an unambiguous current result, so BuildConfirmed is not assigned. Next input is the owner correction plus one same-attempt accepted admission tuple.

### Current revision and build boundary

Core revision is `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Source review confirms image length, PC and SHA guards, fixed producer refusal text, bounded `OverflowException`, identity-bound context reuse and separate canonical, boundary, source, effect-map and image domains. The current handoff records a mapping compile blocker at `Cpu8080P0StaScheduleInput.cs:78`, where `MemoryOperations` is an `IReadOnlyList` but `.Length` is used. Earlier build evidence cannot be assigned to this revision, and the handoff marks the current state BuildBlocked. Runtime and independent CPU oracle remain NotRun.

The local source-level vector still supports the normal STA candidate with four effects, `PC=0103` and 13 T-states. Refusal codes include `FG04-ADMISSION-IMAGE`, `FG04-ADMISSION-BYTES`, `FG04-ADMISSION-DIGEST`, `FG04-ADMISSION-PRODUCER`, `FG04-ADMISSION-IDENTITY` and `FG04-ADMISSION-REFUSED`. The next external receipt must bind one AttemptId across image, canonical BIR, boundary, source and effect-map bytes, exact lengths and lowercase SHA pins, decoded SourceText, PC/A, same-revision source bindings, identity-bound projection, Host custody/lease/budget, Deployment closure and TargetMemoryProfileV1.

### Current evidence reconciliation

Core HEAD is `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Source review confirms the normal typed result fields, separate digest checks and refusal codes `FG04-ADMISSION-IMAGE`, `FG04-ADMISSION-BYTES`, `FG04-ADMISSION-DIGEST`, `FG04-ADMISSION-PRODUCER`, `FG04-ADMISSION-IDENTITY` and `FG04-ADMISSION-REFUSED`. The handoff contains conflicting build records across concurrent revisions and lock states, so this vector record assigns no BuildConfirmed status. Runtime and independent CPU oracle remain NotRun.

The next receipt remains one accepted same-attempt admission result with canonical, boundary, source, effect-map and image bytes plus exact lowercase SHA pins, source symbols, identity result, Host custody/lease/budget, Deployment codec closure and TargetMemoryProfileV1. The source-level STA expectation remains four ordered effects, PC=0103 and 13 T-states.

### FG-02 pin gate review · $id · SourceReviewed / Proposed / Blocked

Core HEAD dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a. Reviewed [PinnedProcessOp.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedProcessOp.cs), [SemanticBirAdmission.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs) and [PinnedStepSchedule.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStepSchedule.cs). The canonical, source and effect-map hashes remain separate and the scheduler pin gate precedes semantic projection and execution admission. Current build evidence is the reported selective Core Release --no-restore result with 0 errors and 0 warnings, while concurrent edits remain in the worktree, so this record does not extend that result. Next input is the mapping owner correction and one same-attempt accepted admission tuple with matching pins.

### FG-02 source digest consistency · $id · SourceReviewed / Proposed / Blocked

Core HEAD dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a. Reviewed ProcessOp, SemanticBirAdmission and scheduler source. Exact canonical BIR bytes flow through independent canonical, source and effect-map hashing, then the typed ProcessOp result and scheduler pin gate. No producer defect was found. Reported Core Release --no-restore evidence is 0 errors and 0 warnings, while concurrent worktree edits remain, so no additional BuildConfirmed claim is made. Next input is the mapping owner correction and one same-attempt accepted admission tuple.

### Oracle record after admission review

Current Core HEAD is `044f639308f7739088d0f5381fd4d5601baa1a18`. The production admission boundary exposes source-level accepted projection only after identity context, image shape and digest, exact artifact bytes, independent canonical/source/effect-map hashes, typed ProcessOp success and semantic reader success. Current refusal vocabulary includes `FG04-ADMISSION-IDENTITY`, `FG04-ADMISSION-PIN`, `FG04-ADMISSION-IMAGE`, `FG04-ADMISSION-BYTES`, `FG04-ADMISSION-DIGEST`, `FG04-ADMISSION-PRODUCER`, `FG04-ADMISSION-READER`, `FG04-ADMISSION-REFUSED`, plus reader codes `FG04-SOURCE-UTF8`, `FG04-SOURCE-TEXT`, `FG04-BOUNDARY`, `FG04-EFFECT`, `FG04-SOURCE`, `FG04-SSA`, `FG04-CANONICAL-BIR` and `FG04-JOIN`.

The local accepted projection still represents the four ordered STA effects, `PC=0103` and 13 T-states. Runtime execution, independent CPU oracle and same-attempt Host qualification remain NotRun. Existing handoff build records refer to earlier revisions and are not reassigned to this HEAD.

### FG-02 canonical flow review · $id · SourceReviewed / Proposed / Blocked

Core HEAD  44f639308f7739088d0f5381fd4d5601baa1a18. Reviewed ProcessOp and its admission path. Exact canonical BIR bytes are hashed in the producer, compared with the expected digest, and carried separately from BoundaryIdentity. Source and effect-map bytes remain independent pin domains. No producer defect was found. Reported selective Core Release --no-restore build has 0 errors and 3075 warnings. Next input is the same-attempt accepted admission tuple and mapping owner result.

### PC=FFFF oracle provenance recheck · 2026-12-29 · Proposed / Blocked / NotRun

Current Core HEAD is `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397`. The source-derived wrap candidate remains unchanged: input image SHA-256 `50789D4146908C029502AA3DD8B61D76D325D2791EBC8D27C577DEF9C9B9C07A`, output image SHA-256 `8F81A4DBAF148973A41D5ED846BF55CBF01F6F6672680539A29719D8CC933501`, opcode fetch `FFFF:32`, operand reads `0000:00` and `0001:00`, store `0000:5A`, final `PC=0002`, and `13T`. The store overwrites the wrapped opcode byte; these values are expected effects, not a runtime qualification result.

The compiler provenance is still insufficient to promote this candidate to an independent CPU oracle. The historical local response file SHA-256 is `7A4580AF2E82FD1B7CF5B3607A35259EF1D67848862CEEA92538D0B1A5AE0723`, length `23592`, and contains one `/checked-` token, but it is not bound to the exact Csc invocation, source revision, response-file path, output image, or receipt for this vector. `Memory.ReadAddress` and `Registers.ReadImmediate` use explicit unchecked casts; `Ops.STA` uses `ProgramCounter += 3`, so the FFFF wrap still requires an exact same-attempt compiler/toolchain receipt proving the effective overflow context. No new build, test, restore or runtime execution was performed.

The next independent-oracle receipt must bind one AttemptId and InvocationId to: exact compiler executable/version and target framework; complete argv and response-file bytes/SHA; `/checked` or `/checked-` flags and project/compiler options; source file paths, exact bytes and SHA for Cpu.cs, Ops.cs, Registers.cs, Memory.cs, Utils.cs and `emu8080.Core.csproj`; input/output image bytes, lengths and SHA; PC/A and interrupt/halt state; ordered four effects with addresses/data and memory versions; final PC and cycle count; canonical BIR, boundary, source and effect-map bytes/SHA; and Host custody, lease and revalidation. CPU/sample and qualifier must approve that receipt before the vector can move beyond Proposed/NotRun.

The independent CPU oracle, runtime execution and Host same-attempt qualification remain `NotRun`. The separate digest domains remain `BoundarySha256`, `SourceSha256`, `EffectMapSha256`, `CanonicalBirSha256` and full `ImageSha256`; none may be substituted for another.

### FG-02 refusal evidence review · $id · SourceReviewed / Proposed / Blocked

Core HEAD 17eb9964f97a3107f9c44ea5a0f1ed4a77e09397. ProcessOp initializes Success and Refusal outputs, refuses empty canonical bytes, hashes exact canonical bytes, and refuses expected digest mismatch before publishing Success. CanonicalBirSha256 remains separate from BoundaryIdentity. No producer change was needed. Next input is the mapping owner result and an accepted same-attempt admission tuple.

### Identity admission result exposure · 2026-12-29 · SourceReviewed / Runtime NotRun

At Core HEAD `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397`, the current local diff adds nullable `SemanticBirAdmissionResult.Identity` of type `CoreIdentityAdmission`. The identity-bound admission overload copies `context.Identity` into the result only when semantic admission succeeds, and returns null identity on refusal. Source-level identity facts remain the bounded object/storage analysis, alias proofs, CPU/registers/memory IDs, accumulator and PC storage IDs, and source span. This exposes the identity proof already built before digest admission. It does not establish a runtime-accepted STA vector. Existing PC=0100/FFFF candidates, image hashes and prior reported build are unchanged; runtime execution and independent CPU/sample approval remain `NotRun`.

### FG-AUD-27/33 prepared producer build evidence · $id · SourceReviewed / BuildConfirmed / Proposed

Core HEAD 198c85197cdff866c204d2b894fb54ea04edba0e. The prepared boundary path in PinnedProcessOp.cs is connected from SemanticBirAdmission with a shared canonical snapshot and memory image. The reported Frontend.Roslyn Release --no-restore build completed with 0 errors and 3075 warnings. This BuildConfirmed status covers the named project only. Runtime, mutation and qualification remain NotRun. Next input is the accepted prepared result and matching scheduler pins.

### PC=FFFF compiler-provenance recheck · 2026-12-29 · SourceReviewed / Proposed / NotRun

At Core HEAD `ef42f6d81635301e411a8a00da7bec7e38c02070`, the PC=FFFF candidate remains source-derived only. Its expected tuple is unchanged: input image SHA-256 `50789D4146908C029502AA3DD8B61D76D325D2791EBC8D27C577DEF9C9B9C07A`, output image SHA-256 `8F81A4DBAF148973A41D5ED846BF55CBF01F6F6672680539A29719D8CC933501`, fetch `FFFF:32`, operand reads `0000:00` and `0001:00`, store `0000:5A`, final `PC=0002`, and `13T`. The wrapped store self-overwrites the fetched opcode location in the expected architectural image.

No same-attempt compiler receipt or independently held CPU/sample result was found for this revision. The previously recorded response-file digest `7A4580AF2E82FD1B7CF5B3607A35259EF1D67848862CEEA92538D0B1A5AE0723` and `/checked-` token remain historical evidence only. They are not bound here to an exact Csc executable/version, invocation, response-file path and bytes, source revision, output image, or Host custody. Explicit unchecked casts in `Memory.ReadAddress` and `Registers.ReadImmediate` plus `Ops.STA` PC arithmetic do not by themselves prove the effective compiler overflow mode.

Therefore this entry does not promote the candidate to an independent CPU oracle. Runtime execution, independent CPU/sample approval and Host same-attempt qualification remain `NotRun`. The next required receipt must bind one AttemptId and InvocationId to the exact compiler/toolchain, complete argv and response-file bytes/SHA, overflow flags, source bytes/SHA, input/output images and SHAs, ordered effects, memory versions, final PC/cycles, and separate `BoundarySha256`, `SourceSha256`, `EffectMapSha256`, `CanonicalBirSha256` and `ImageSha256` domains.
