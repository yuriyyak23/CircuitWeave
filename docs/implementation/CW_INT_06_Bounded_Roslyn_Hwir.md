# CW-INT-06 — bounded exact-symbol Roslyn → canonical HWIR candidate

**Owner:** CircuitWeave Core (S4). **Status:** partial implementation, integration Blocked; not Verified.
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

## Migration and downstream gates

1. CW-INT-03 must independently supply actual immutable sidecar + source
   bytes + PE/PDB/refs/current Csc closure. This single-file byte snapshot is
   a narrow candidate input, not the full Processor chunk transport.
2. CW-INT-04 must verify body/assembly/define/source identity and multi-lock.
   DescribeSource is an authoring/test fingerprint convenience, NOT an
   independent source authority or proof receipt.
3. CW-INT-05 must opt in the new frontend through existing
   HardwareCompilationCoordinator and its session; do not create another
   executor, evidence gate or compiler pipeline.
4. CW-INT-08/CIRCT emits candidate RTL only. P06/P02 independent evidence
   decides acceptance; target observations and Physical signoff are distinct.
   Studio remains read-only.

## QA and truth status

Clean-host commands (run twice to compare actual log SHA):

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

At preparation time this execution environment lacks dotnet and DNS access
for direct Git cloning. Therefore local build/test execution and actual
candidate digest capture are NotRun. The CI job must be judged by its
actual exit status and captured raw log hashes; absence of a native run
is not a passing hardware proof.

Outstanding / Blocked: real pinned Golden AddWord + SubWord byte-replay,
verified Csc reference/define/PE/PDB closure via CW-INT-03/04,
CW-INT-05 composition, compile/test replay on .NET 11, CIRCT ToolBridge
pin/cancel/timeout/symlink cases, independent RTL acceptance, FPGA/ASIC
target and Physical signoff. No cross-repo producer modification is made.
