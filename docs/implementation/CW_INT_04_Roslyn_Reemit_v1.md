# CW-INT-04 — independent Roslyn source re-emission slice (partial; NO-GO)

**2026-11-19.** Core-owned \`master\` baseline:
\`26724fc70a1cb7c403aa50d8e0f41383202a22ac\` (post-merge of PR #7,
#2, #3 and #4). [Architecture master plan](../roadmap/circuitweave/11_Compiler_Pipeline_Automation_Master_Plan.md),
[CW-INT-04 specification](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md),
[P02 owner](P02_RESOLVER_EVIDENCE_GATE.md), [CW-INT-03 input](CW_INT_03_Strict_Bridge_Import.md).

## Why this PR exists

Previous CW-INT-04 PR #7 added a versioned scalar multi-binding **snapshot**
but did not supply a production implementation of
\`IIndependentBindingSourceVerifier\`. The former P02 fixtures were synthetic
and could not establish an actual method, source closure, PE or PDB.
This PR adds a **bounded actual Roslyn re-emission consumer**, without giving
authority to unqualified HardwareBridge facts or introducing a second
resolver, execution graph or evidence gate.

### Exact implemented profile

\`RoslynIndependentBindingSourceVerifier\` is injected behind the **existing**
\`HardwareBindingResolver\`. Input is
\`RoslynIndependentBindingCapture\`, which immediately clones bounded UTF-8
source bytes, metadata reference images, PE, PDB, a strictly canonicalized
v0.2 manifest, Roslyn version and a target. No file is opened or written by
the verifier; there are no native subprocesses or fallback synthetic receipts.

Its deliberately limited compiler profile is:
\`CSharp15;DLL;Release;Deterministic;Safe;Unchecked;NullableDisable;PortablePdb\`
with zero preprocessor defines, analyzers, custom resources, source generators
or custom Csc switches. Missing or unknown options **cannot** be inferred.
The exact byte-ordered source and metadata reference collection is recompiled
using the pinned Roslyn runtime. PE **and** portable PDB must match captured
artifact bytes byte for byte.

The already-owned \`RoslynHardwareSymbolResolver\` resolves the exact
assembly, declaring type, overload, return type and source method.
\`RoslynOwnedBodyClosureAnalyzer\` independently analyzes every statically
owned method and rejects metadata-only body dispatch, ambiguous calls,
unowned helpers, recursion, virtual/generic dispatch, compiler errors,
and excess method count. \`RoslynScalarEffectPreflight\` is applied to
each owned executable method to rule out unsupported effects.

Only combinational \`wrap\`, latency 0, initiation interval 1, source-derived
scalar ports with explicit signed/unsigned return are eligible.
The manifest must explicitly declare semantic ID
\`roslyn-scalar-owned-graph-sha256:<derived owned graph digest>\`; no external
HardwareBridge semantic label is taken as proof. Mixed-sign cast behavior,
clock/reset, memory, complex state, partial programs and generic
instantiations are **refused** in this supported subset.

### Added source/lock parent fields

\`HwSourceClosure\` gains **three optional fields** for backward compatibility:

- \`PrimaryPdbDigest\` — actual independently reproduced portable PDB SHA-256
- \`CompilerInputsDigest\` — domain-separated canonical ordered source/ref
  bytes, Csc profile, claimed SDK pin, Roslyn version, PE and PDB SHA-256
- \`OwnedBodyGraphDigest\` — independently computed method identity, body
  digests and exact call edges, including helper references

The existing \`hwp-scalar-v1\` / \`hwbindings.lock/v0.1\` serialization
and source-closure hash remain unchanged. The opt-in
\`hwp-scalar-multi-v1\` / \`hwbindings.lock/v0.3\` **requires all three**
parent hashes and includes them in the canonical lock source-closure digest.
\`HardwareBindingLockCodec.RequireCurrent\` must re-derive **every binding**;
changing PDB, Csc inputs, graph, target, SDK, source symbol or any extra
manifest entry invalidates the full multi-lock. No implicit downgrade.

P02 now checks that caller-supplied parent pins match independently returned
pins, and returns typed refusal
\`HWB0311\` (capture), \`HWB0312\` (PE/PDB),
\`HWB0313\` (owned graph/semantic), \`HWB0314\` (Csc profile);
legacy \`HWB030*\` refusals remain. Exceptions do not issue admission.

## Integration / migration

For each supported source-owned method, capture **actual** read-only original
source bytes, every compiler metadata reference image and matching compiled
PE/PDB in a separately owned immutable workspace. Authenticate the repository
commit/file tree and source immutability **outside** this verifier. Build a
v0.2 manifest with exact source SHA-256, symbol digest, declared compiler
profile and \`roslyn-scalar-owned-graph-sha256:\` contract. Construct
\`RoslynIndependentBindingCapture\`; call
\`RoslynIndependentBindingSourceVerifier.Capture(binding)\` for fresh
material pins, pass the captured \`Closure\` to the same
\`HardwareBindingResolver.Resolve\` for independent re-evaluation, then
create/replay with existing \`HardwareBindingLockWriter\` /
\`HardwareBindingLockCodec.RequireCurrent\`. The scalar path still uses
the original lock version, while 2+ binding multi uses v0.3.

**Do not** use \`Capture\` alone as evidence that the Golden Git tree,
SDK executable, source repository commit or actual Physical target was
authenticated. The manifest's \`source.commit\` and \`sdkPin\` are selectors/
claims, not independent Git object or executable binary attestation.
The trusted CLI/Coordinator composition root has **not** been changed to
implicitly enable this subset. Explicit opt-in is required.

## Test commands (on a clean .NET 11 SDK/C# 15 host)

\`\`\`sh
dotnet --info
dotnet restore tests/CircuitWeave.CWINT04.RoslynSource/CircuitWeave.CWINT04.RoslynSource.csproj
dotnet build tests/CircuitWeave.CWINT04.RoslynSource/CircuitWeave.CWINT04.RoslynSource.csproj -c Release --no-restore
dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT04.RoslynSource
dotnet run -c Release --project tests/CircuitWeave.P02.BindingResolution
dotnet run -c Release --project tests/CircuitWeave.Bindings.Lock.Smoke
dotnet run -c Release --project tests/CircuitWeave.P08.Orchestration
git diff --name-only origin/master...HEAD
git status --short
\`\`\`

The new smoke uses **real in-memory Roslyn PE and portable PDB**
from test source bytes, not a fake PE/JSON verdict. It asserts exact
emission, source+metadata closure, canonical lock replay, multiple roots,
wrong method signature/assembly/generics, forged source/PE/PDB,
metadata-only source promotion, target/Csc/version drift, hidden binding,
missing verifier, cancellation and three new parent mutations.
The P02/lock/P08 command lines remain mandatory regression controls.
The test is not an RTL-equivalence or Golden CPU proof.

## Known limitations and downstream blockers

- **Blocked — independent Git source attestation:** this bounded material
  consumer does **not** verify Git tree/commit membership, actual SDK
  executable or MSBuild evaluation. It freezes and recomputes captured
  bytes, so the invoker must supply authenticated current repository
  capture plus independent compiler-executable receipts. A matching SHA
  from a Bridge sidecar is insufficient.
- **Blocked — complete Csc options:** no support yet for arbitrary
  \`/define\`, \`/nullable\`, \`/unsafe\`, \`/checked\`, platform/strong-name
  switches, reference aliases, compilation generators, types with
  constructed generic arguments or large Processor closure. Reject
  rather than guess.
- **Blocked — inter-module dataflow graph:** multi-lock covers all exact
  roots and helper call graphs, not ports/channels/memory/clock edges
  across HWIR modules. No authority for CPU-wide graph assembly.
- **Blocked — Coordinator accepted path:** existing singleton
  \`CompileAsync\` guard remains in force. No hidden upgrade to
  \`Verified\`, accepted RTL, toolrun receipt, FPGA or ASIC signoff.
  P02/P06 independent evidence remains mandatory.
- **NotRun until independently exercised:** Golden source byte-before/
  after capture, real pinned HybridCPU compiler PE/PDB/SDK, symlink/
  TOCTOU replay, native ToolBridge pins and clean-host EDA chain.
- **Cross-repo:** no producer JSON change is required in this slice.
  Future Bridge export schema or full Csc profile needs a separately
  reviewed \`HybridCPU-Compilers\` PR. Golden C# and Studio remain
  unchanged.

This is a **scoped production implementation**, not closure of the entire
CW-INT-04 DoD or a full Processor/Physical qualification receipt.
