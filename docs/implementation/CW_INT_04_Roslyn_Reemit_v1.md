# CW-INT-04 — independent Roslyn source re-emission slice (partial; NO-GO)

Current status: [STATUS](../current/STATUS.md) and [COMPATIBILITY](../current/COMPATIBILITY.md). This document retains its dated baseline, target dependencies and historical receipts; it does not establish current qualification or supersede approved contracts.

**2026-11-19.** Core-owned `master` baseline:
`26724fc70a1cb7c403aa50d8e0f41383202a22ac` (post-merge of PR #7,
#2, #3 and #4). [Architecture master plan](../roadmap/circuitweave/11_Compiler_Pipeline_Automation_Master_Plan.md),
[CW-INT-04 specification](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md),
[P02 owner](P02_RESOLVER_EVIDENCE_GATE.md), [CW-INT-03 input](CW_INT_03_Strict_Bridge_Import.md).

## Why this PR exists

Previous CW-INT-04 PR #7 added a versioned scalar multi-binding **snapshot**
but did not supply a production implementation of
`IIndependentBindingSourceVerifier`. The former P02 fixtures were synthetic
and could not establish an actual method, source closure, PE or PDB.
This PR adds a **bounded actual Roslyn re-emission consumer**, without giving
authority to unqualified HardwareBridge facts or introducing a second
resolver, execution graph or evidence gate.

### Exact implemented profile

`RoslynIndependentBindingSourceVerifier` is injected behind the **existing**
`HardwareBindingResolver`. Input is
`RoslynIndependentBindingCapture`, which immediately clones bounded UTF-8
source bytes, metadata reference images, PE, PDB, a strictly canonicalized
v0.2 manifest, Roslyn version and a target. No file is opened or written by
the verifier; there are no native subprocesses or fallback synthetic receipts.

Its deliberately limited compiler profile is:
`CSharp15;DLL;Release;Deterministic;Safe;Unchecked;NullableDisable;PortablePdb`
with zero preprocessor defines, analyzers, custom resources, source generators
or custom Csc switches. Missing or unknown options **cannot** be inferred.
The exact byte-ordered source and metadata reference collection is recompiled
using the pinned Roslyn runtime. PE **and** portable PDB must match captured
artifact bytes byte for byte.

The already-owned `RoslynHardwareSymbolResolver` resolves the exact
assembly, declaring type, overload, return type and source method.
`RoslynOwnedBodyClosureAnalyzer` independently analyzes every statically
owned method and rejects metadata-only body dispatch, ambiguous calls,
unowned helpers, recursion, virtual/generic dispatch, compiler errors,
and excess method count. `RoslynScalarEffectPreflight` is applied to
each owned executable method to rule out unsupported effects.

Only combinational `wrap`, latency 0, initiation interval 1, source-derived
scalar ports with explicit signed/unsigned return are eligible.
The manifest must explicitly declare semantic ID
`roslyn-scalar-owned-graph-sha256:<derived owned graph digest>`; no external
HardwareBridge semantic label is taken as proof. Mixed-sign cast behavior,
clock/reset, memory, complex state, partial programs and generic
instantiations are **refused** in this supported subset.

### Added source/lock parent fields

`HwSourceClosure` gains **three optional fields** for backward compatibility:

- `PrimaryPdbDigest` — actual independently reproduced portable PDB SHA-256
- `CompilerInputsDigest` — domain-separated canonical ordered source/ref
  bytes, Csc profile, claimed SDK pin, Roslyn version, PE and PDB SHA-256
- `OwnedBodyGraphDigest` — independently computed method identity, body
  digests and exact call edges, including helper references

The existing `hwp-scalar-v1` / `hwbindings.lock/v0.1` serialization
and source-closure hash remain unchanged. The opt-in
`hwp-scalar-multi-v1` / `hwbindings.lock/v0.3` **requires all three**
parent hashes and includes them in the canonical lock source-closure digest.
`HardwareBindingLockCodec.RequireCurrent` must re-derive **every binding**;
changing PDB, Csc inputs, graph, target, SDK, source symbol or any extra
manifest entry invalidates the full multi-lock. No implicit downgrade.

P02 now checks that caller-supplied parent pins match independently returned
pins, and returns typed refusal
`HWB0311` (capture), `HWB0312` (PE/PDB),
`HWB0313` (owned graph/semantic), `HWB0314` (Csc profile);
legacy `HWB030*` refusals remain. Exceptions do not issue admission.

## Integration / migration

For each supported source-owned method, capture **actual** read-only original
source bytes, every compiler metadata reference image and matching compiled
PE/PDB in a separately owned immutable workspace. Authenticate the repository
commit/file tree and source immutability **outside** this verifier. Build a
v0.2 manifest with exact source SHA-256, symbol digest, declared compiler
profile and `roslyn-scalar-owned-graph-sha256:` contract. Construct
`RoslynIndependentBindingCapture`; call
`RoslynIndependentBindingSourceVerifier.Capture(binding)` for fresh
material pins, pass the captured `Closure` to the same
`HardwareBindingResolver.Resolve` for independent re-evaluation, then
create/replay with existing `HardwareBindingLockWriter` /
`HardwareBindingLockCodec.RequireCurrent`. The scalar path still uses
the original lock version, while 2+ binding multi uses v0.3.

**Do not** use `Capture` alone as evidence that the Golden Git tree,
SDK executable, source repository commit or actual Physical target was
authenticated. The manifest's `source.commit` and `sdkPin` are selectors/
claims, not independent Git object or executable binary attestation.
The trusted CLI/Coordinator composition root has **not** been changed to
implicitly enable this subset. Explicit opt-in is required.

## Test commands (on a clean .NET 11 SDK/C# 15 host)

```sh
dotnet --info
dotnet restore tests/CircuitWeave.CWINT04.RoslynSource/CircuitWeave.CWINT04.RoslynSource.csproj
dotnet build tests/CircuitWeave.CWINT04.RoslynSource/CircuitWeave.CWINT04.RoslynSource.csproj -c Release --no-restore
dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT04.RoslynSource
dotnet run -c Release --project tests/CircuitWeave.P02.BindingResolution
dotnet run -c Release --project tests/CircuitWeave.Bindings.Lock.Smoke
dotnet run -c Release --project tests/CircuitWeave.P08.Orchestration
git diff --name-only origin/master...HEAD
git status --short
```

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
  `/define`, `/nullable`, `/unsafe`, `/checked`, platform/strong-name
  switches, reference aliases, compilation generators, types with
  constructed generic arguments or large Processor closure. Reject
  rather than guess.
- **Blocked — inter-module dataflow graph:** multi-lock covers all exact
  roots and helper call graphs, not ports/channels/memory/clock edges
  across HWIR modules. No authority for CPU-wide graph assembly.
- **Blocked — Coordinator accepted path:** existing singleton
  `CompileAsync` guard remains in force. No hidden upgrade to
  `Verified`, accepted RTL, toolrun receipt, FPGA or ASIC signoff.
  P02/P06 independent evidence remains mandatory.
- **NotRun until independently exercised:** Golden source byte-before/
  after capture, real pinned HybridCPU compiler PE/PDB/SDK, symlink/
  TOCTOU replay, native ToolBridge pins and clean-host EDA chain.
- **Cross-repo:** no producer JSON change is required in this slice.
  Future Bridge export schema or full Csc profile needs a separately
  reviewed `HybridCPU-Compilers` PR. Golden C# and Studio remain
  unchanged.

This is a **scoped production implementation**, not closure of the entire
CW-INT-04 DoD or a full Processor/Physical qualification receipt.


## 2026-11-20 follow-up: opt-in Csc supported-profile matrix v2 (partial)

**Base:** Core `master@18caf04768df6abf31f5517dbb489e7fea2e1c7e`;
Bridge `master@797b6dd4fc1c7a44f958ebb22d43e745d0e6938c`.
This versioned extension is additive to the original narrow fixed profile.
It is NOT an import of Bridge's claimed method roles or Csc options, an
authenticated Golden Csc invocation, a managed proof, or a change to P02/P06
evidence promotion. Existing v0.1 and v0.3 lock formats are unchanged.

| Captured dimension | Legacy implicit v1 | Explicit `circuitweave.roslyn-csc-reemit-profile/v2` | Refusal |
|---|---|---|---|
| Source and metadata | Bounded, sorted by relative path | Every source and reference path explicitly listed in actual capture order, with immutable bytes; complete PE+PDB re-emission | Missing/stale/ambiguous/colliding file or changed PE/PDB |
| Csc argv | Fixed internal `CSharp15;DLL;Release;Deterministic;Safe;Unchecked;NullableDisable;PortablePdb` | Exact *limited* ordered vector: `/target:library`, `/out:<AssemblyName>.dll`, `/langversion:15.0`, `/optimize+`, `/deterministic+`, `/unsafe-`, `/checked-`, `/nullable:enable\|disable`, `/debug:portable`, optional sorted `/define:...`, then `/reference:<relative path>` per image and each source path | Any missing, extra, unsupported, reordered or contradictory switch (HWB0314) |
| Defines | None | 0..16 distinct sorted ASCII identifiers, each <=64 chars; applied to Roslyn parse | Wrong define with a self-consistent revised argv changes re-emitted PE/PDB (HWB0312); inconsistent argv refused (HWB0314) |
| Nullable | Disabled | Explicit `enable` or `disable`; applies to Roslyn compilation | Missing/unsupported mode or argv mismatch |
| Checked arithmetic / unsafe | Unchecked, safe | Explicit `checked-`, `unsafe-` only | Checked, unsafe, generic and external-call bodies refused; no equivalence claim |
| Language / output | C# 15 preview runtime, release deterministic DLL, portable PDB | Explicit C# `15.0`, release deterministic DLL and portable PDB only | Other LangVersion, `/debug`, `/optimize`, output modes rejected |
| SDK/Roslyn | Manifest SDK claim + runtime Roslyn version | SDK pin must agree with manifest; Roslyn runtime assembly bytes SHA-256 must match claimed v2 pin and runtime version check | Stale binary/version mismatch; **full SDK/Csc executable origin remains Blocked** |
| Generators / analyzers | None | Mandatory empty inventories of generators, analyzers and generator-produced source paths | Any such stage/bytes currently Blocked; no treating generated source as original method ownership |
| Target / locks | Explicit target and scalar port contract; v0.1 single / v0.3 multi | Same exact P02 target/clock/port/method rebind per selected root, each with own graph; all Csc sources still in shared `CompilerInputsDigest` | Wrong helper, source symbol, graph, target, clock, port, lock parent or incomplete closure refused |

`RoslynCscProfileV2` is a frozen Core-owned typed material object, **not a
transport parser for arbitrary Bridge argv**. Constructor and runtime stages
bound counts, lengths, paths, and SHA-256 inputs before emitting. It does not
accept a silent fallback to the legacy profile when a v2 profile is supplied.
The v2 compiler-input digest uses the separate
`CircuitWeave/independent-csc-source-closure/v2` domain and preserves the
declared input order and complete typed option record. `CscArguments` must
equal the supported canonical sequence, not an uninterpreted argv digest.
Unknown `/pathmap`, `/features`, `/reference` aliases, resources, custom
strong name, response files and source generators remain unsupported.

**Independent root rebind:** a source capture may contain independently
selected roots across separate `.cs` files. Each root's
`RoslynHardwareSymbolResolver` selection and
`RoslynOwnedBodyClosureAnalyzer` graph are independently recomputed.
`BodyReferenceDigests` includes only helper-owned *source files* actually
reachable from that root, while `CompilerInputsDigest` covers every source
and metadata reference included in the whole compilation; metadata images
cannot be promoted to executable body ownership. Extra compilation units
are neither silently asserted as helpers nor omitted from the compiler input
parent. `ResolveAll` and v0.3 `RequireCurrent` must separately verify
every binding and lock parent. No v0.1 downgrade.

**What this tests:** the expanded CW-INT-04 managed console fixture compiles
three synthetically authored source trees (two distinct source-owned method
roots plus one independent helper source) using actual Roslyn PE+portable PDB
emission, freezes those emitted bytes, then independently re-emits per root.
Mutations cover wrong define and argv, compiler assembly hash, profile and SDK
pin, wrong source/reference ordering, generator/analyzer/extra Csc inputs,
checked mode, source/helper modification, PE/PDB mismatch, graph/port/clock/
target and stale multi-lock parent. It tests a real executable Roslyn compiler
against **synthetic** source inputs; binaries are frozen in that test run,
**not externally archived Golden PE/PDB fixtures**.

**CI receipt:** `.github/workflows/cw-p02-binding-resolution.yml` runs the
existing P02/lock contract tests then two exact invocations of the CW-INT-04
console harness on the repository's `global.json` SDK pin. The job publishes
raw stdout/stderr, both process exit codes, SHA-256 digests of raw logs,
`dotnet --info`, and `git` head/base where available. Results are not Passed
until the actual run/job logs and artifact hash have been examined.

### Remaining explicit NO-GO gates, with owners

1. **R1 / HardwareBridge, Blocked:** task-time, independently trustworthy
   full Csc argv, complete source/reference/generator/analyzer/compiler image,
   PE/PDB and SDK receipts for the actual Golden checkout, including no-write,
   clean/dirty source pre/post audit. Bridge's
   `hybridcpu.hardwarebridge.csc-observation/v2` records are unqualified and
   do not themselves authenticate a Csc execution.
2. **R2 / HardwareBridge + CW-INT-03 Core importer, Blocked:** validated
   transported source/metadata roles with independently trusted live source
   identity and exact external observed input vector; the R2 index crosswalk
   cannot identify executable body owners on behalf of this verifier.
3. **CW-INT-04 / Core, Blocked:** arbitrary real Golden argv outside the v2
   allowlist, emitted-generator execution (not merely provided bytes), real
   cross-project metadata origin, actual external compiler executable and SDK
   attestation. Do not approximate unsupported switches or claim multi-project
   Processor closure.
4. **P02/P06 / Core, unchanged:** independent evidence receipt, RTL proof
   and verification ladder are required after *any* admitted C# source;
   this PR cannot promote to Verified or AcceptedRTL.
5. **Golden before/after SHA / HardwareBridge QA host, NotRun here:** original
   worktree and approved isolated Csc/SDK host are not available to the Core
   authoring environment. This PR does not touch Golden.

**Local authoring execution:** `dotnet`, MSBuild and Csc are absent;
`dotnet restore/build/run` are **NotRun locally**, not Passed. Native EDA
and real Golden checkout were neither accessed nor required. CI results must
be obtained separately from the actual GitHub Actions job.

### 2026-11-22 local profile-capacity follow-up

The bounded V2 source/reference profile ceiling is now 2,048 rows per role and 4,096 ordered Csc arguments, while existing aggregate byte budgets and option allowlists remain enforced. On SDK `11.0.100`, the CW-INT-04 executable passed 187 checks and independently re-emitted exact PE/PDB bytes for two roots from a synthetic 129-source/129-reference Csc profile; P02 resolution and locking passed, and reordered reference paths were refused. The emitted PE/PDB hashes are `8f21608896927f80c2a7c4a31ecd80e6eb567b25f38ad4334015faa49640e456` / `20ca0ab14bbb3812fa37a340d9a9084e2d723f0c137d4ec4db0ef1c67d3ca529`. Receipt: `artifacts/processor-20261114/core-csc-profile-capacity-20261122/receipt.json` (SHA-256 `5417b3b2b390118c006da0658467c9d5d0cbee1d3b8085daebe0fc896363ec70`). Analyzer, generator and generated-source inputs remain refused; the full Golden Csc input set still cannot be independently replayed or admitted. This local result does not supersede the historical authoring-host note above or establish hosted CI, provenance, trust, RTL or Processor acceptance.
