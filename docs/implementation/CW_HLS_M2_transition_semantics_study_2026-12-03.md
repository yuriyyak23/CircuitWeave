# M2 transition semantics study

**Current boundary · 2026-12-04:** This is a research record, not an accepted CPU model. The observed CLR transitions below remain `ResearchOnly`; no frontend/HWIR admission follows from them. ADR-0020 still bounds state, memory and timing admission; ADR-0021 describes only a future immutable-ROM profile; ADR-0022 covers imported MSBuild edge effects. Current M0 capture remains blocked on the universal HardwareBridge contract. For live pins and the latest M6 replay, see [Core STATUS](../current/STATUS.md) and [implementation progress](CW_HLS_Progress_and_Gaps_2026-11-29.md).

## Exact captured CPU Step/reset boundary — 2026-12-03

The scratch harness under `TempEnv/m2-step-research-20261203` recompiles seven exact captured files after verifying each SHA-256 against the retained source pins. Its receipt is [step-boundary-receipt.json](../../artifacts/csharp-hls/m2-cpu-step-boundary-20261203/step-boundary-receipt.json), SHA-256 `9d2fe003d2b4f132514a3ecb2a6bdb9cf7fd35d32a1d23ae236ba818d1d891fb`. The receipt also pins harness `Program.cs` SHA-256 `dd7cfa075dcb985edd3c68c9c33e18238b336d9bc8470beb89dfff8298f1a4fb`, project SHA-256 `4641e7f73a200c1b26e18853529b100b203a5457d492469e0ec606dc2016fc76`, command, .NET runtime 11.0.0, SDK 11.0.100 and Windows 10.0.26300. `dotnet run --project TempEnv/m2-step-research-20261203/StepBoundaryStudy.csproj -c Release` exited 0: NOP returns 4 and increments PC once; after `Cpu.Reset`, a queued value `0x05` persists, the bus interrupt-enabled flag remains true, and `Step` reads `Memory[0x05]` as `DCR_B` (returns 5, B becomes `0xff`, PC becomes 1). The supplied Memory is unchanged by reset. Unsupported opcode `0x0c` returns fallback 4 and leaves PC/B unchanged. HLT returns 7 without PC advance and leaves no persistent halted state, so repeated `Step` dispatches the same opcode. EI invokes its bus callback synchronously while PC is still 0, then advances it to 1; if the callback throws, the bus flag stays changed while PC increment is skipped. A queued byte is dispatched even when `Bus.InterruptEnabled` is false. A CALL at `SP=1` writes the first return-address byte to memory[0], then throws on its next negative index; PC and SP remain unchanged, and the first memory write is not rolled back. Captured `OUT` returns 8 and advances PC by two; `IN_D8` returns 10 and advances PC by one, despite both having TODO port bodies. The API returns `Int32` and has no cycle accumulator property.

These are observed CLR behaviors only. They do not define what a hardware tick is, interrupt sampling/acknowledgment, reset scope, event ordering, or temporal equivalence. In particular, treating queued interrupt data as a memory address is recorded as source behavior, not endorsed architecture. The study is `ResearchOnly`, `incomplete-unqualified`; no lowering, frontend admission or canonical HWIR change is authorized. The isolated compile emitted one CS8618 warning in captured `Bus.cs` about the event field; this is a source warning, not a harness failure.

**Status:** Research only; no behavioral model, canonical HWIR change or frontend admission is approved. **Date:** 2026-12-03.

## Question

What evidence and representation would let Core preserve a C# object's state transition behavior when lowering beyond the existing exact scalar/clocked profiles? This study is the prerequisite to M2 implementation and informs M3 timing and M4 memory decisions. It does not choose a CPU architecture or change `hwir/v0.1`.

## Current evidence and boundary

- [ADR-0020](../adr/ADR-0020-bounded-state-memory-timing-admission.md) accepts only a fail-closed admission boundary. Existing scalar modules are pure/combinational; bounded clocked cases require their exact explicit reset/initialization and enable rules.
- `SequentialIntentPreflight` reports structural observations only. It does not establish a transition function, source equivalence, cycle schedule or RTL acceptance.
- The 8080 `Utils.Increment` and `Utils.Decrement` overloads accept and mutate `Registers`; their complete methods remain refused. The isolated return-expression projections do not authorize those state effects.
- CPU execution also reads/writes `Memory`, mutates `Registers` and uses control flow. Static lookup arrays such as `Utils.ParityTable` are currently mutable CLR arrays; they do not prove ROM intent.
- Golden sources remain the behavioral authority and must not be changed for producer tests.

## Exact captured effect inventory: byte increment/decrement

This inventory uses four source byte arrays extracted from the retained exact-capture publication's `captured-sources.json`; no local Golden source was edited. The chain is now verified: the [route receipt](../../artifacts/csharp-hls/m0-8080-capture-20261202/live-publication-unsigned-shift-20261203/generator-route-receipt.json) (SHA-256 `2f0edec5805a3fbac2f0b74df8b5681f7d6cbc9ec48393e277daee498548c384`) binds raw capture `fb8da335c72210c852ba77c6a7d9d3e5aceb7a7facc46bb3f4688452c7bd171d` to attached capture `78f63c7fe1fbacf5e5eebaccf2e1305f9f52f29c2d5b81b07601215008377e17` and request `8bbfd8a0412dd3783c02bb338203cd866ad2fa67f90de7b83e76f05fb9cdc76f`. The [atomic receipt v5](../../artifacts/csharp-hls/m0-8080-capture-20261202/live-publication-unsigned-shift-20261203/publication/snapshots/154dc56fd0f61c21164fcb8bb22178875a63aa3ec3967aa19b54301063182108/csharp-hls-atomic-receipt.v5.json) (SHA-256 `c3ead5bd7991a24119ebf3a48ff1b2c64c1d6012681d2ca5d79feaf0a70fb868`) pins that attached capture/request and `captured-sources.json` SHA-256 `c11b3e2c016455ad26364a6573e8a3898462b23aba5f8b0d24bd1fa2ebfe68fb`. The extracted harness files match the four decoded capture entries byte-for-byte; see the [retained handoff](../../artifacts/csharp-hls/m0-8080-capture-20261202/live-publication-unsigned-shift-20261203/retained-handoff.json) and [transition receipt](../../TempEnv/m2-decrement-transition-20261203/decrement-transition-receipt.json), SHA-256 `66008540c1fc78aea110efdbd70f01a8a45180589d0da9e295d2d7ce7d00f285`. Extracted source pins: `Utils.cs`, 2,501 bytes, SHA-256 `1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6`; `Registers.cs`, 1,960 bytes, SHA-256 `25229be90ff98e669bcef1088e6d77adb69cda0b8388f18df9cd9c4ae236a1f6`; `Flags.cs`, 4,007 bytes, SHA-256 `1074eb1636b4ed44bd55689516ad3cc1b00c7b18f106ef7acfff55d33f7239fd`; `Memory.cs`, 1,272 bytes, SHA-256 `278737b9a909624f3b4555f81ed28b97036b2e45c5d7829e8d720e497e3f764b`.

An isolated research harness compiled those four exact source files and exhaustively evaluated all 256 input bytes × 256 initial raw flag bytes (65,536 cases). All 256 captured parity-table entries matched an independent even-popcount calculation. For `r = u8((int32)a - 1 & 0xFF)`, the observed complete flags-byte transition is `F' = (F & 0x3B) | (r == 0 ? 0x40 : 0) | (r & 0x80) | (evenParity(r) ? 0x04 : 0)`. Every other `Registers` field remained unchanged. A runtime mutation of `ParityTable[255]` changed only the resulting parity bit, confirming that this dependency is mutable in the captured CLR type. A width mutant `(a - 1) & 0x7F` first diverged at `a=0`. Reproduction: `dotnet run --project TempEnv/m2-decrement-transition-20261203/TransitionStudy.csproj -c Release`; see [source harness](../../TempEnv/m2-decrement-transition-20261203/Program.cs), [receipt](../../TempEnv/m2-decrement-transition-20261203/decrement-transition-receipt.json), and [run log](../../TempEnv/m2-decrement-transition-20261203/run.log). This is executable source-transition evidence only, not a Core frontend/HWIR lowering, clock/tick contract, or producer equivalence proof; retain the current refusal.

### Exact captured `Increment` transition · 2026-12-03

The paired [increment harness](../../TempEnv/m2-increment-transition-20261203/Program.cs) compiles the same four captured files and first checks their exact SHA-256 pins against the attached-source inventory. It enumerates all `UInt8` inputs and all 256 raw prior flag bytes (65,536 pairs); an independent `BitOperations.PopCount` oracle checks all 256 parity-table entries. The observed full flags-byte transition is `F' = (F & 0x33) | (r == 0 ? 0x40 : 0) | (r & 0x80) | (evenParity(r) ? 0x04 : 0) | (aux(r) ? 0x08 : 0)`, where `r = u8((int32)a + 1)` and the captured auxiliary expression is `aux(r) = (((r & 0x0f) + 0x0f) & 0xff) > 0x0f`. It is true when the incremented result's low nibble is nonzero, including input `a=0`; this is the captured source behavior, not an instruction-set correction. Carry/reserved bits and every other `Registers` data field remain unchanged. The deliberate semantic mutant using original `a` instead of `r` for AuxCarry diverges first at `a=0`.

Reproduce with `dotnet run --project TempEnv/m2-increment-transition-20261203/IncrementStudy.csproj -c Release`. Receipt: [increment transition receipt](../../artifacts/csharp-hls/m2-increment-transition-20261203/increment-transition-receipt.json), SHA-256 `df4208a3322b64b53f984de1b363ddb4e34d3f889add3ebea6d3078832c55e35`; run log SHA-256 `91c5a4ed4eb57511827102ed43d6b9dc572ec827ecb1e236af8e1201c8c2d64b`. This is research over the pinned captured CLR source and its mutable parity table. It establishes no event/tick boundary, state ownership, intermediate setter observability, frontend admission, HWIR, RTL or target behavior; keep the complete method refused under ADR-0020.

## Exact captured `DCR_B` instruction boundary · 2026-12-03

This harness binds the current retained raw capture `fb8da335…bd171d` through route receipt `2f0edec5…548c384` to attached capture `78f63c7f…08377e17`, request `8bbfd8a0…b9cdc76f`, atomic receipt v5 `c3ead5bd…49b68`, and `captured-sources.json` SHA-256 `c11b3e2c…fe68fb`. It verifies each receipt's actual bytes and decodes each ordinary source entry to compare against the harness's local copies. Source inventory remains `incomplete-unqualified`; this is byte-pinned research and does not qualify the full compile closure. Pinned inputs: `Ops.cs` `b8ec21f1…1414b44a`, `Cpu.cs` `27ff0a5a…ad540f14`, `Utils.cs` `1f8e84a0…14caf77b6`, `Flags.cs` `1074eb16…3f7239fd`, `Registers.cs` `25229be9…e236a1f6`, `Memory.cs` `278737b9…e3f764b`, and `Bus.cs` `929a9079…99bd77ac`.

Across all 256 `B` values × all 256 prior raw PSW bytes, direct `Ops.DCR_B` and ordinary `Cpu.Step` dispatch with memory[PC]=`0x05` agree: `B' = u8(B-1)`, Zero/Sign/Parity from `B'`, Carry/AuxCarry/reserved bits preserved, other register fields unchanged, PC advances by one, and the handler returns 5. The PC wrap case `0xffff → 0x0000` also passes. An unregistered `0x0c` control returns the fallback 4, logs unsupported, and leaves state and PC unchanged. A `DCR_M` witness separately observes `Memory[HL]` `0x00→0xff`, PC+1 and return 10; broader memory semantics are out of scope.

The interrupt path has a separate source-level surprise: `AddInterrupt(0x05)` queues the byte, but `Cpu.Step` passes that dequeued byte to `ProcessOp` as `loc`; `ProcessOp` reads `memory[loc]`. With memory[5]=`0x00`, the observed operation is NOP, returning 4 and incrementing the current PC once. This records captured source behavior, not an asserted correct interrupt contract. Reproduce with `dotnet run --project TempEnv/m2-dcr-b-boundary-20261203/DcrBStudy.csproj -c Release`; the clean `dotnet build ... -c Release --no-restore` passed with 0 warnings/errors (build log SHA-256 `9c1796a52075138b87373524e6e24290a4a83551e78ccabebab06941f7f62b0b`). [Receipt](../../artifacts/csharp-hls/m2-dcr-b-boundary-20261203/dcr-b-boundary-receipt.json), SHA-256 `ab762cf86f15951bb906873ef955a87b1928f3e07020a52406b2d4ae8558adc9`; [run log](../../artifacts/csharp-hls/m2-dcr-b-boundary-20261203/run.log), SHA-256 `c501a20d9809c3d22536cc10d400c365bf48e44f49e83eb99063c663a3adbc1c`.

This study makes no choice among handler invocation, `Cpu.Step`/instruction retirement, or cycle-level event as the HLS boundary. The returned integer `5` is source evidence, not a clock-latency contract. No state ownership, reset/timing model, frontend admission, canonical HWIR, RTL or target qualification is approved; retain current refusals and `Unmapped` status.

| Source operation | C# scalar computation | State/effect projection | Contract question exposed |
|---|---|---|---|
| `Utils.Increment(byte a, Registers state)` | `byte` is u8; `a + 1` is signed Int32 with range 1..256; cast to `UInt16` is in range; `bRes = result & 0xff` then narrowing to byte is defined modulo 256. Return is u8. | Writes `Zero` from low byte equal to zero (`a=255`), `Sign` from bit 7 of low byte, `Parity` through `Utils.GetParity(bRes)`, and `AuxCarry` through `((bRes & 0x0f) + 0x0f) > 0x0f`. It leaves `Carry` and all `Registers` data fields unchanged. | The captured AuxCarry expression is based on the incremented low byte: it is true when that byte's low nibble is nonzero, not when the input low nibble overflows. Do not silently substitute intended 8080 behavior for the observed C# relation. `Parity` additionally reads mutable `Utils.ParityTable`. |
| `Utils.Decrement(byte a, Registers state)` | `byte` is u8; `a - 1` is signed Int32 in -1..254; masking with `0xff` yields 0..255; narrowing is in range. Return is u8, with `a=0 → 0xff`. | Writes `Zero` when result is zero (`a=1`), `Sign` from result bit 7, and `Parity` through `Utils.GetParity(result)`. It leaves `Carry`, `AuxCarry`, and all `Registers` data fields unchanged. | The transition is not solely a function of `a` and prior flags while parity depends on the mutable static lookup table. |

Both methods reach state through `Registers.Flags`; `Flags` stores bits in a private byte and its setters preserve unrelated bits. Each method performs sequential calls to individual flag setters, so an exact transition contract must state whether intermediate writes or exceptions are observable. The initializer-only source write audit for `ParityTable` does not prove immutability against reflection or replacement of the private static field. Until the ROM intent contract is approved, keep this dependency explicit and retain the current `HWR0400` full-method refusal. Existing pure `IncrementLowProjection`/`DecrementLowProjection` fixtures establish only their return computations; they do not establish these complete methods' effects or parity authority.

This is an evidence table, not a transition model: it does not choose whether all five flags form one packed state byte, whether an invocation is one hardware tick, how reset/enable/stall compose, or whether source exceptions are observable. A future M2 candidate must decide and test those points against exact captured bytes before an ADR can approve implementation.

## Candidate boundaries to compare

1. **Explicit structural state binding.** Each field/register and update point is declared by typed intent, while the implementation is lowered to a bounded one-cycle profile. This fits only state cases whose reset, enable and next-value behavior map exactly to an already validated profile.
2. **Behavioral transition representation.** Define a versioned state vector and a total next-state/output function, then separately define how one source invocation relates to one or more hardware steps. This can express more behavior, but requires explicit initialization, event ordering, memory effects and a temporal equivalence contract.
3. **Defer.** Keep stateful methods and CPU execution refused until one bounded subsystem has a complete typed contract and independent reference checks.

The current accepted choice is **defer** under ADR-0020. Alternatives 1 and 2 are research candidates only; no new HWIR node or request field is authorized.

## Invariants required before a decision

- A state owner and instance identity are explicit; C# object identity or method names do not imply hardware registers.
- Every state element has a defined bit width, signedness, initial value, reset behavior and ownership. Constructor/default CLR initialization must not silently become hardware reset.
- Each transition defines read-before-write/write-before-read behavior, multiple writes to one state element, enable/stall precedence, and observables at the step boundary.
- Arithmetic specifies promotions, overflow mode, narrowing and shifts. Unsupported or ambiguous behavior refuses before publishing candidate HWIR.
- Calls, exceptions, arrays, external effects and loops are either fully represented with typed effects or refused. A side-effect-free helper projection does not admit its enclosing stateful method.
- Memory has a separate address/read-result/latency/port/collision contract under M4; the transition model cannot smuggle an array into a ROM or one-cycle RAM.
- Timing and scheduling are separate from the transition function under M3. A latency/II declaration is not proof of source-cycle correspondence.
- Existing `hwir/v0.1` bytes, digests and reader behavior remain unchanged until an approved versioned migration plan exists.

## Required decisions

Before a future ADR can approve M2 implementation, answer:

1. Is one Core tick a C# method call, an instruction boundary, a retirement event or another explicit event? Which outputs are observable at that boundary?
2. Which state belongs to a `Registers` instance, the processor, a bus or an external environment? Can multiple instances be composed, and how is aliasing represented?
3. How do reset, constructor initialization, enable, stall, interrupt/exception and simultaneous state writes interact? Which precedence is observable?
4. Does one source operation map to exactly one tick, or can it take multiple ticks? Where is latency represented, and how are cycle traces compared?
5. Which state conversions are lossless? How are signedness, truncation, overflow, uninitialized values and unsupported states refused?
6. What submodule boundary is independently testable without importing a guessed CPU-wide model?

M3 must separately decide hard timing constraints versus objectives, deterministic schedule construction and infeasibility evidence. M4 must separately decide address validity, read result, read latency, enabled/disabled access, ports, aliasing, read-during-write, initialization/reset and memory ownership. M10–M14 remain their own research tracks and cannot be inferred from this M2 study.

## Separate M10–M14 research gaps

- **M10 optimization:** ADR-0017 covers deterministic pass planning, not the semantics-preservation journal, optimization authority, PPA uncertainty or the acceptance threshold for an optimized candidate.
- **M11 caching:** no cache-key/invalidation contract or cold/warm/corruption/concurrent-publication criteria are established. Cache hits must not weaken source, toolchain or artifact identity checks.
- **M12 capability composition:** component/profile capability boundaries and Studio evidence-consumption rules need an explicit contract before composing generated blocks or promoting a composed result.
- **M13 ABI/CIL:** the direction remains research-only; no comparative prototype or decision documents what CIL/ABI evidence would preserve source semantics and compiler identity.
- **M14 provider bridge:** ADR-0016 proposes the pinned bridge, but provider-by-provider pins, isolation, resource budgets, cancellation, licensing and evidence authority are not generalized.

Each item needs its own bounded research result and, where behavior or compatibility changes, a separately reviewed ADR. None authorizes implementation under the M2 decision study.

## Compatibility and failure behavior

No schema version, codec, digest domain or existing profile changes in this research. Current diagnostics remain authoritative: unmodeled state/reset/timing stays refused (`HWI0304`/frontend diagnostics); unmodeled memory wiring stays refused (`HWI0306`); structural preflight remains `NotEstablished`. Missing identity, incomplete initialization, conflicting effects, ambiguous ordering or a temporal relation with no executable oracle must fail closed before creating a non-`Unmapped` publication. A future schema proposal must state how old bytes remain readable and how old digests remain domain-separated.

## Evidence required for a future ADR

- A precise transition table for one bounded subsystem, including every state field, input, output, reset/init case, enable/stall case and effect.
- An independent reference model derived from unchanged captured Golden bytes, with source/capture SHA, configuration and compiler profile pinned.
- Positive boundary vectors for every field and transition branch, plus negative cases for reset precedence, simultaneous writes, aliasing, overflow and unsupported effects.
- A deliberately mutated next-state/output implementation that the independent comparison rejects with a counterexample.
- Exact-cycle trace comparison if M3 is in scope; otherwise explicitly limit the claim to a pure next-state function and keep timing `NotEstablished`.
- Canonical serialization, compatibility and digest-domain tests before proposing any HWIR version change.
- A separate RTL check and separate target qualification; candidate generation is not signoff.

## Next gate

First obtain the owner-approved complete M0 capture/import closure. Then select one bounded state subsystem, complete its transition table and independent reference model, and review a separate ADR covering state boundary, compatibility, refusal diagnostics and executable acceptance tests. Until the applicable decision and contract are accepted, keep `Increment`, `Decrement`, memory helpers and CPU-wide lowering refused.

## Exact captured `DCR_M` memory transition · 2026-12-04

The isolated harness `TempEnv/m4-dcr-m-study-20261204/Program.cs` rechecks its seven local source files against the retained `captured-sources.json` byte-for-byte, and binds raw capture `fb8da335c72210c852ba77c6a7d9d3e5aceb7a7facc46bb3f4688452c7bd171d`, attached capture `78f63c7fe1fbacf5e5eebaccf2e1305f9f52f29c2d5b81b07601215008377e17`, request `8bbfd8a0412dd3783c02bb338203cd866ad2fa67f90de7b83e76f05fb9cdc76f`, route receipt SHA-256 `2f0edec5805a3fbac2f0b74df8b5681f7d6cbc9ec48393e277daee498548c384`, atomic receipt v5 SHA-256 `c3ead5bd7991a24119ebf3a48ff1b2c64c1d6012681d2ca5d79feaf0a70fb868`, and captured-source inventory SHA-256 `c11b3e2c016455ad26364a6573e8a3898462b23aba5f8b0d24bd1fa2ebfe68fb`. The inventory remains `incomplete-unqualified`; this is not complete graph evidence.

`dotnet run --project TempEnv/m4-dcr-m-study-20261204/DcrMStudy.csproj -c Release` passed on .NET 11.0.0 (exit 0). The run covered all 256 byte inputs × 256 raw prior PSW values at each HL address `0x0000`, `0x0001`, `0x2400`, `0x3fff`, `0xffff` (65,536 pairs per address), plus all 65,536 representable UInt16 HL addresses. The independent oracle observed `u8(value - 1)` written to the same `memory[HL]`, Zero/Sign/Parity from the result, preservation of Carry/AuxCarry/reserved bits, PC+1, return 10, unchanged other registers, and unchanged adjacent sentinels. The negative control writing to `HL XOR 1` was detected. Receipt: [M4 DCR_M study](../../artifacts/csharp-hls/m4-dcr-m-study-20261204/dcr-m-study-receipt.json), SHA-256 `28d1a55d7d49e5b27aa0eef8e0bc60b0b9d2f3b9bd365bceab230289154ffb0a`, 2,375 bytes. Harness SHA-256 `5d8b2c5077c490f5e58a9253b0e5569504a8146cdf56e4e11386fe8e9ee66802`, 10,172 bytes; project SHA-256 `d20d17a6dfbf5501803b0c7236007632b97856c798a3e8dad5a971087905af6f`, 344 bytes; run log SHA-256 `865a1e76b94273bf70272be3dbfc773ddcf3ff1e3dcba8a3fb9575a11aa08a72`, 384 bytes.

This is source transition evidence only. `Memory.Load` constructs a 64 KiB array; this experiment does not establish RAM/ROM intent, memory ports, latency, enabled/disabled access, initialization/reset, alias/read-during-write, ownership, or a clock/tick boundary. No HWIR/RTL or frontend admission is approved; target qualification is `NotEstablished`, and keep the broader memory operation refused under ADR-0020.

## Exact captured `MVI_M` dispatch, alias and failure-order study · 2026-12-04

The isolated harness `TempEnv/m4-mvi-m-study-20261204/Program.cs` checks seven source SHA pins and compares each local file byte-for-byte against the retained `captured-sources.json` inventory at run time. It checks opcode `0x36` through `Cpu.Step` and compares direct `Ops.MVI_M` against dispatch over the entire 64 KiB memory plus every register and flag. In the disjoint case it checks all registers/flags and adjacent plus PC+2 sentinels. `HL=PC+1` records the resulting self-alias value; `HL=PC` shows opcode dispatch selected 0x36 before the operation overwrote that address. At `PC=0xffff`, operand index 65536 throws before destination mutation and PC advance. An executed PC+2 source-offset mutant writes `0xA1`; an independent PC+1 oracle expects `0x5C` and rejects it.

Command: `dotnet run --project TempEnv/m4-mvi-m-study-20261204/DcrMStudy.csproj -c Release`; exit 0 on .NET 11.0.0. Receipt: [MVI_M study](../../artifacts/csharp-hls/m4-mvi-m-study-20261204/mvi-m-study-receipt.json), SHA-256 `578f018bdf25a517407ad1166093dae091575d21d39f90257d302f168287117c`.

This records only the captured CLR transition and operation ordering. Return value 10 is an observed `Int32`, not proof of latency. It does not settle RAM/ROM intent, memory ports, read latency, enabled access, initialization, hardware collision semantics, state ownership or tick/scheduling. Source inventory remains `incomplete-unqualified`; no frontend/HWIR admission, RTL verification or target qualification is established.
