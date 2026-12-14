# Shared effect IR and Actual ADC vertical slice · 2026-12-14

**Status: fact-checked proposal; implementation gate not yet met.** This note records the nearest coherent HLS/EDA slice after checking the Actual8080 ADC fixture and the current Core/HWIR boundaries. It does not define a wire format, change admission policy, or authorize ADC-specific lowering.

## Verified source behavior

The probe fixture is `tests/CircuitWeave.CWINT06.Actual8080AdcPrototype/Fixtures/inputs/emu8080.Core/Ops.cs`. Its private `ADC` helper first computes and narrows `(ushort)(a + b)`, then reads Carry and branches. The set-Carry branch increments the intermediate result and calls the three-argument `CalcAuxCarryFlag`; the clear-Carry branch calls the two-argument overload. Both paths next call `CalcSZPC(ushort)`, increment `ProgramCounter`, and return the low byte. The caller-side accumulator (`A`) write is outside this helper and belongs in the effect closure only when the exact captured entry point is a caller wrapper such as `ADC_B`.

The observed helper closure includes both `CalcAuxCarryFlag` overloads; `CalcSZPC(ushort)`; `CalcZeroFlag(ushort)`, `CalcSignFlag(ushort)`, `CalcParityFlag(byte)` and `CalcCarryFlag(ushort)`; packed flag accessors `GetBit`/`SetBit`; and `Utils.GetParity(byte)` when parity is included. `Flags` stores the flags in one `_flags` byte, while the helpers perform separate bit-level read-modify-writes. `CalcSZPC` writes Zero, Sign, Parity, then Carry. The existing probe checks block and helper-call order but records calls, assignments and increments as `NotLowered`; its nested expression walk retains unsupported cases instead of claiming a complete effect trace.

Evidence anchors:

- Fixture helper and callers: `tests/CircuitWeave.CWINT06.Actual8080AdcPrototype/Fixtures/inputs/emu8080.Core/Ops.cs` (private ADC around lines 87–102; wrappers around line 899 onward).
- Packed flags and helper writes: `tests/CircuitWeave.CWINT06.Actual8080AdcPrototype/Fixtures/inputs/emu8080.Core/Flags.cs` (storage and accessors around lines 15–25, 88–105).
- Probe closure and refusal markers: `tests/CircuitWeave.CWINT06.Actual8080AdcPrototype/RoslynAdcCfgProbe.cs` (closure around lines 30–37, CFG and effect refusal around lines 286–355, order checks around lines 454–505).
- Existing common pure boundary: `src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs` and `src/CircuitWeave.Frontend.Hwir/BehavioralFunctionHwirMaterializer.cs` (the materializer requires `ProvenPure`).
- Current architecture review and owner decisions: [generic effect-transition review matrix](CW_HLS_generic_effect_transition_review_matrix_2026-12-14.md).

## Recommended semantic boundary

Keep ordinary SSA values and versioned architectural state distinct. A generic internal transition may describe typed read/write targets, state versions, ordered operations and path predicates; it must not infer registers, clocks, reset, latency or commit cycles. Those physical meanings require a separately accepted temporal profile.

For ADC, the abstract behavior is `F(a, b, PSW, PC) -> (result, PSW', PC')`, but a valid representation must retain the actual conditional sequence. The initial arithmetic is not `Add(a,b,ReadCarry)` unconditionally: the current source computes `a+b` first, reads Carry, and conditionally performs a different AuxCarry helper/write path. Then each path reaches the ordered Z/S/P/C writes, PC increment and return. Packed PSW aliases, path predicates, source conversions, branch joins, and return-to-state association must be explicit or fail closed. Exceptional/partial-write behavior must be represented or excluded only by evidence that the exact helper closure is total and nonthrowing.

The current test-only checkpoint in `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/Experimental/BehavioralEffectTransitionPrototype.cs` separates typed SSA values and versioned state. It models ordered pure Compute, state reads and writes, per-target versions, exhaustive Boolean path predicates, exact return-state versions, and explicit disjoint-target proofs. The Carry-shaped diamond exercises computation before Carry is read. An enabled counter exercises the same model outside 8080.

Calls, throws and partial writes remain open. The next design step is to describe exact helper effects and prove totality or specify refusal for unsupported closures. Actual ADC remains `NotLowered`; the common materializer requires `ProvenPure`. Immutable parity ROM feasibility runs in parallel under ADR-0021.

## Explicit architecture constraint

The following separate implementations are explicitly undesirable because they duplicate the boundaries being modernized and undermine common semantics and evidence:

- ADC-specific BIR;
- ADC-specific HWIR materializer;
- ADC-specific ToolBridge;
- ADC-specific Studio workspace;
- ADC-specific qualification infrastructure.

ADC-specific fixtures, source binding, compatibility tests and an independent ADC state-transition oracle are appropriate. They must exercise common effect semantics and the ordinary producer, publisher, loader and qualification paths.

## Gates and retry conditions

1. **Generic effect model:** obtain Core Behavioral IR and Verification owner decisions for target identity, typed values, state versions, CFG joins/path predicates, aliases/overlap, expression order, exceptions/partial writes, and state association at return. Add independent oracle and mutation evidence. Preserve pure lowering, strict legacy and `CWHLS1017`.
2. **Actual capture:** accept the applicable ADR-0028 observation and capture exact compiler inputs, exact owned symbol, transitive helper closure, compiler/runtime identities and proof of actual Csc consumption. Stable `/analyzerconfig` paths and bytes alone do not prove consumption. Keep U2 `NotRun` and `sdkClosureComplete=false` until proven.
3. **Parity ROM:** resolve the ADR-0021 contract; prove exact 256-byte content and independent entry-by-entry/RTL equivalence before claiming full ADC parity equivalence.
4. **Common lowering and publication:** after the semantic and capture gates, use common effect→validated canonical HWIR lowering, pinned safe ToolBridge, ordinary atomic Core Design Set publisher, and ordinary non-WinUI UIv2 loader. Verify bytes, lengths, SHA-256, top, request SHA, producer identity, requested/effective mode, and failure/cancel last-good preservation.
5. **RTL and acceptance:** compare against an independent state-transition oracle. Keep Source→RTL `Unmapped` without an applicable signed v3 declaration/endpoint binding; leave RTL `NotRun` if no safe emitter is available. Native GUI and qualification remain separate gates.

This proposal is retryable when the generic owner decisions and applicable ADRs are accepted and the exact-run capture/helper closure is established. Until then, the current evidence remains diagnostic `NotLowered`, with actual RTL, publication and Studio import `NotRun`, and qualification `NotEstablished`.

## Existing plan crosswalk and current owners

| Work | Existing IDs | Owner / dependency | Closure evidence | Current status |
|---|---|---|---|---|
| Shared typed values/effects, CFG predicates and joins | U4-CW-B1/B2; S1–S2; CW-INT-06; `BIR-MULTIOUT-GENERIC-PIPELINE-01` | Core Behavioral IR; depends on accepted generic contract and exact symbol/source identities | Same builder and typed semantics across equivalent forms; independent oracle, negative/mutation cases and prior-profile regression | Proposed. Test-only model extended with Compute; latest run `NotRun`. |
| State-transition semantics and temporal separation | U5-CW-T/M/S; S3; ADR-0020 | Core Contracts/HWIR with Verification; depends on accepted state/effect and temporal profiles | Snapshot/commit semantics tested independently; exact state ownership and exception/partial-write rules | Not implemented for this ADC path; hardware timing is not inferred. |
| Actual ADC inputs and helper closure | U2-CW1, U2-HB1, U2-HB2; U5-HB-F; CW-INT-06; ADR-0028/0030 | Core producer + HardwareBridge capture owners; depends on accepted actual-observation contract | Exact Csc invocation/consumption, source and owned-symbol pins, complete helper/compiler/runtime closure, typed request and companions | Existing fixture capture is diagnostic only; production Csc consumption `NotEstablished`, U2 `NotRun`. |
| Immutable parity table | U5-CW-M/S; S4 adjacent ROM profile; ADR-0021 | Core ROM/profile owner; parallel feasibility task | Accepted typed immutable intent, exact 256 bytes/digest, independent full-table and RTL proof | Mutable `GetParity` remains refused; implementation not accepted. |
| Common effect→HWIR and ordinary publication | U6-CW-H/IP; S6; CW-INT-06; ADR-0023 | Core HWIR/publisher; depends on accepted semantic input and versioned readers before writer/host | Canonical HWIR validation, pinned ToolBridge, atomic Design Set/manifest/receipt; fail/cancel preserves last-good publication | NotRun for actual ADC; no specialized ADC materializer/bridge. |
| Actual RTL and state oracle | U7-E1; CW-INT-10/11/12 as applicable | Verification; depends on common lowering and safe emitter | Independent transition oracle, full required vector space, semantic mutation and exact RTL pins | NotRun; Source→RTL `Unmapped` without applicable signed v3 binding. |
| Ordinary UIv2 import and native acceptance | U3-ST1; U8-ST-Q | Studio UIv2 owner; depends on accepted host contract and ordinary Core publication | Fresh project/TFM/config/root selection, explicit mode/reasons, exact identities, durable last-good refusal/cancel checks; native GUI separate | Actual ADC import `NotRun`; no ADC-specific workspace. |
| Regression recovery | Local proposal in [recovery checklist](../current/REGRESSION_RECOVERY_2026-12-14.md) | Primary assigns by row; depends on exact bytes, accepted RID policy and reviewed HB integration | Per-row closure criteria; no official GitHub backlog update implied | 1/9 closed locally; task 9 remains open pending custody and current wiring review. |
| Qualification readiness | U8-HB-Q, U8-CW-Q, U8-ST-Q; M0-Q, M6-Q, M8-Q | Qualification owner; depends on exact immutable package, independent pins/custody and applicable accepted decisions | Clean-host deployment/acceptance evidence for each scoped gate | M0-Q `Blocked`; M6-Q/M8-Q `NotRun`; overall `NotEstablished`. |

The parallel work division for this cycle is 70% shared effect/state and ADC semantic path (primary), 20% current-head regression/build recovery (scoped CI agents), and 10% qualification custody/readiness (scoped evidence agent). Each task is counted once by its primary result; work on the synthetic six-output ALU and the Actual8080 sample is not reopened.

The state-only checkpoint passed the locked SDK 11.0.101 runner. Its receipt predates the test-only relocation and Compute extension. The latest Compute build and runner remain `NotRun`. Read-only review found that the swapped-predicate mutation should assert the selected path and its expected return/state together. See [STATUS recheck r8](../current/STATUS-recheck-2026-12-14-r8.md).
