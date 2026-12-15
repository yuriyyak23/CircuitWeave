## Hosted semantic recheck · 2026-12-16

The full BehavioralMultiResultPrototype Release suite passed after the storage-location and const-field guard changes. Non-8080 compiled C# and independent oracle checks passed. The separate BoundedRoslyn runner remains blocked on the missing pinned AddWordImmediate evidence package. RTL remains NotRun and SourceToRTL Unmapped. See [current receipt](../current/CWINT06-hosted-recheck-2026-12-16.md).

# CW-INT-06 — bounded exact-symbol Roslyn → canonical HWIR candidate

> **Scope note:** This is the bounded S4 scalar-front-end slice, not the complete general C# HLS producer. The current versioned capture → generator route → semantic request → producer → Studio publication is tracked in [C# HLS producer progress and gaps](CW_HLS_Progress_and_Gaps_2026-11-29.md). This frontend remains one narrow supported lowering profile; it does not imply broad C# language or hardware qualification.

**Owner:** CircuitWeave Core (S4). **Status:** bounded scalar candidate frontend implemented; the general producer integration exists on current Core, while independent verification and broader language/hardware qualification remain open.
**Base:** CircuitWeave master 555672232e46cb4e8b157e2d1b1db1e873c4194e;
HardwareBridge master 94f59223b36659c9162620224f91349ac79fb896.
See [execution spec](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md), [master plan](../roadmap/circuitweave/11_Compiler_Pipeline_Automation_Master_Plan.md),
[Core plan PR #1](https://github.com/yuriyyak23/CircuitWeave/pull/1) and [Bridge plan PR #4](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/4).

## Code and compatibility

- PinnedRoslynCandidateInputs snapshots ONE UTF-8 source and ONE actual corelib
  PE byte image, source-relative path, source assembly and ordered Csc defines.
  No source path read and no Golden writes. SHA-256 domain
  CircuitWeave/roslyn-bounded-candidate-inputs/v1 binds source bytes, reference
  image, compiler flags, defines, SDK/language/Roslyn/profile/backend strings.
  This is a caller-supplied pin, NOT a compiler SDK or PE/PDB attestation.
- BoundedRoslynHardwareFrontend implements existing IHardwareFrontend.Extract.
  Reuses RoslynHardwareSymbolResolver, RoslynOwnedBodyClosureAnalyzer,
  RoslynHardwareBodyInspector (IOperation + CFG/effects/definite assignment),
  FailClosedHardwareIrValidator and the canonical HWIR serializer.
- RoslynHardwareFrontend remains the unchanged compatibility adapter for
  historical pinned Golden AddWord/SignExtendWord. No automatic routing.
  Existing coordinator and evidence gates remain the only owners.
- Output is hwir/v0.1, canonical codec v1, existing hwp-scalar-v1 profile,
  typed origin and line/column on each emitted operation, deterministic n0000
  node IDs. HwSourceSymbolIdentity and digest are candidate identity only.
  No evidence references are emitted.

## Supported subprofile and refusals

Allowed: exact single source-owned static, non-generic method and verified
same-source helper closure (up to 16); one straight-line CFG with initialized
locals/parameters/final return; primitive sbyte, byte, short, ushort, int,
uint, long, ulong, bool; unchecked + - * & | ^, integer literals and
Roslyn constant values, explicit width-preserving bitcast, truncation,
signed extension and zero extension (intermediate sign bitcast preserved).
The follow-up CW-INT-06/S4 scalar extension also admits primitive 32/64-bit
`<<` and `>>` (Roslyn LeftShift/RightShift), built-in `~` and unchecked
unary `-` only when the primitive operand/result types agree exactly.
The right operand of shifts must have Roslyn type System.Int32: shift count
is reduced modulo 32 or 64 by pre-qualified HWIR `shl32_mask5`,
`lshr32_mask5`, `ashr32_mask5`, `shl64_mask6`, `lshr64_mask6`,
`ashr64_mask6` opcodes. Signed left operands are bitcast to unsigned
two-state patterns, signed right-shifts choose ashr, and the shift count
is sign-extended before unsigned 64-bit bitcast. This preserves negative
shift counts, C# sign extension, and unchecked two's-complement wrap.
No new HWIR opcode/schema or backend/verification authority is introduced;
the existing hwp-scalar-v1 accepted opcode subset is reused.
HWIR max 64 nodes, source max 8 MB, PE max 32 MB; at most 32 sorted Csc
defines. Overflow wrap, no faults, latency 0, II 1, no clock/reset.

Refused: checked conversions/arithmetic/negation, unsupported implicit promotions,
user-defined operator or overload, short/ushort shift promotion, C# `>>>`
(unsigned-right-shift; no separately qualified lowering), non-owned helper,
recursion, dynamic
dispatch, heap/array/alias, assignment after initialization, fields, pointer,
native/unsafe, async/await, throw/EH, branch/loop/switch/phi, unknown
effects, X/Z/four-state, state/memory/IP/timing, unsupported shifts or
conditionals. Branches are intentionally NOT admitted in this version.

## Current producer integration boundary

At Core HEAD `8c7fcdb`, this scalar frontend is available within a broader producer route that captures the exact project inputs, preserves analyzer/generator lineage, builds a versioned semantic request, validates canonical HWIR and publishes candidate RTL with a bounded receipt. The current route and machine-local runtime pins are recorded in the [progress and gaps report](CW_HLS_Progress_and_Gaps_2026-11-29.md).

This CW-INT-06 slice still has a narrower language contract than the project-capture/request pipeline. Capturing a project does not make unsupported syntax admissible. Stateful behavior, hierarchy outside the supported profile, memory/IP, scheduling and equivalence remain separate gates. Candidate RTL is not independently verified; source→HWIR→RTL links remain `Unmapped` unless every exact mapping edge is proven.
## Historical CW-INT-06 regression fixture

These commands exercise the narrow frontend fixture, not the full project-capture or Studio handoff.

    dotnet --info
    dotnet restore tests/CircuitWeave.CWINT06.BoundedRoslyn/CircuitWeave.CWINT06.BoundedRoslyn.csproj
    dotnet build tests/CircuitWeave.CWINT06.BoundedRoslyn/CircuitWeave.CWINT06.BoundedRoslyn.csproj -c Release --no-restore
    dotnet run --project tests/CircuitWeave.CWINT06.BoundedRoslyn/CircuitWeave.CWINT06.BoundedRoslyn.csproj -c Release --no-build
    dotnet run --project tests/CircuitWeave.CWINT06.BoundedRoslyn/CircuitWeave.CWINT06.BoundedRoslyn.csproj -c Release --no-build

The test-owned Golden-shaped AddWord, SubWord and SignExtendWord methods
compile to independent C# IL; a separate test-only bitvector evaluator checks
136 baseline edge vectors plus added signed/unsigned
shift and unary differential vectors using a separate test-owned IL
reference, including shift counts -65/-33/-1/0/1/31/32/33/63/64/65/255
and 32/64-bit sign boundaries. Mutations of ashr→lshr and shift-count
operands remain structurally HWIR-valid but must disagree with the
independent C# reference. Negative/regression tests cover checked overflow, source
identity/define mutation, wrong symbol pin, recursion, external helper,
heap, exception, unknown CFG, loop, cancellation, wrong compiler pin and
immutable caller bytes. A mutation of a structurally-valid add to xor must
be caught by differential against IL. These are NOT actual HybridCPU-v2
Golden source bytes, RTL simulation, formal proof, or real CPU top.

This S4 follow-up changes only frontend lowering, effect preflight, tests,
and this implementation note; no changes to Golden/Bridge/Studio/Coordinator.
Because this is candidate emission only, a structurally admitted shift or
unary operation is not independently Verified until P06 and P02 receipts.

The original S4 preparation note recorded that its environment lacked `dotnet` and direct Git-clone DNS access. That environment statement is historical and says nothing about current checkout verification. No hardware proof follows from this frontend regression fixture.

## Current open gates

The exact current producer acceptance is recorded in the linked report. Still open are independent RTL qualification, wider language and sequential/stateful support, physical target/signoff, native Studio acceptance and reproducible/distributable runtime installation. The current implementation does not authorize Golden source mutation or promote candidate evidence.
