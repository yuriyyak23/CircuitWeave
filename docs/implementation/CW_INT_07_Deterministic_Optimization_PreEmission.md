# CW-INT-07 — P09 pre-emission optimization integration (bounded Core slice)

**Status:** candidate-only integration implemented for review; CW-INT-06 and real
native independent equivalence are **Blocked/NotRun**, not accepted or Verified.

**Base checked:** CircuitWeave `master@555672232e46cb4e8b157e2d1b1db1e873c4194e`
(2026-11-19; roadmap PR #1 merged). Reference audit baseline:
`58a7c44c3353a9c95108192224b5ea190f96464b`.
HardwareBridge `master@94f59223b36659c9162620224f91349ac79fb896`
(PR #4 merged); no HardwareBridge/Golden/Studio edits.

## Contract and migration

- Additive C# request property `HardwareCompilationRequest.PreEmissionOptimization`.
  Null is the existing P08 behavior; there is **no new pass scheduler**, worker
  registry, proof authority, target observer, backend, or accepted-RTL path.
- The request contains `HardwarePreEmissionOptimization(Passes, RunOptions,
  Cache?, ExternalCandidate?)`. The Core Coordinator invokes the existing
  `DeterministicHardwarePassExecutor` between typed HWIR validation and
  `IHardwareBackend.EmitAsync`. Every pass requires nonempty explicit
  `ProfileId`, `ExactOptions` UTF-8 (max 16 KiB) and exact lowercase SHA-256
  `OptionsSha256`. Missing options fail **before** any pass callback.
- Additive `HardwareCompilationResult.PassJournal` and
  `HardwareCandidateResearchResult.PassJournal/ExternalCandidates` properties
  preserve positional constructors and the existing seven `CompilationStage`
  numeric values. Existing callers without the hook are unchanged. The
  `HardwareIrValidation` stage message carries the journal SHA when present.
- Journal schema: `cw-int/pass-journal/v1`. The journal SHA-256 covers UTF-8
  `System.Text.Json` serialization of `schemaVersion,
  originalDesignCanonicalDigest, postDesignCanonicalDigest, entries`; the digest
  does not include itself. Ordered entries include exact pass ID/profile/version,
  options string and hash, plan ordinal/wave, dependency mode, declared effects,
  module ID, cache hit, original/post canonical *module projection* digests, and
  canonical child projection digests for child-reading passes.
- Module projections use the production `CanonicalHwirSerializer` with
  `TopModule = module.Id`, `Modules = [module]`, `Evidence = []`, retaining
  full HWIR schema/toolchain. These are content identities, **not** standalone
  independently proved module semantics or equivalence receipts. Distinguish
  them from whole-design digests and P09 cache keys. CW-INT-07 introduces
  `CircuitWeave/P09/module-pass-cache/v2`: it includes exact options bytes and
  executed profile in addition to the original pinned identity fields.
  Existing v1 in-memory keys must be invalidated/recomputed; no migration of
  old cached bytes into v2 is authorized.
- The versioned journal is returned as a structured in-memory artifact for
  research/consumers. No unqualified disk writer, Golden source write or new
  artifact publication authority is installed. Persistence/signature for release
  artifacts is a downstream **Blocked** integration gate.
- Old P09 direct users may keep `CaptureCanonicalJournal = false`. The
  Coordinator always overrides any caller-supplied validator with its own
  `IHardwareIrValidator`; journal capture is required inside the opt-in
  Coordinator path. Existing P09 fixture cache adapters are **not** qualified
  for real HWIR and must not be enabled in production.

## Runtime gates and rollback

1. Require original `HwValidatedDesign.CanonicalDigest` to match actual
   production serializer bytes; detach it by canonical serialize/deserialize
   before invoking any pass. Retain the original untouched on refusal.
2. Keep the existing deterministic planner/wave dependencies and read/write
   effect checks. Every completed wave is staged privately, revalidated using
   the existing Core semantic HWIR validator and canonical identity checks,
   **then** promoted to the *private* next-wave input. Failed/canceled/timeout
   waves never return an emitted candidate. Cache writes from **all** waves
   are deferred until the entire run succeeds; external cache stores still own
   the atomicity of individual `Put` operations.
3. Validate final HWIR again in Coordinator and bind canonical output digest
   to the journal. Failures stay in `HardwareIrValidation` as CWO0813. The
   research result is always `Candidate` (not Verified).
4. On the **accepted** path, any changed canonical HWIR digest is refused as
   `CWO0814 OptimizationUnproven` even when a deterministic semantic validator
   admitted the structure. An independently authorized *pass-equivalence*
   receipt is not available at this seam. This intentionally refuses even
   semantics-preserving rewrites and may not be weakened by replay, cache hits,
   successful ToolBridge exit, or a Studio snapshot.
5. EXT16 is accepted **only in candidate research** via the existing
   `ExternalOptimizationCandidateExecutor` and its independently qualified
   `IExternalOptimizationSourceGate`, fixed CIRCT/Yosys/ABC profiles, exact
   executable/version/target pins, secure ToolBridge and private Linux 0700
   workspace. The candidate output is a side-channel observation; it never
   replaces typed HWIR or the backend RTL. Unproven EXT16 output never promotes.

## Test matrix and exact commands

From a clean Core checkout of this feature branch on a host with a pinned .NET 11
SDK and the normal repository prerequisites:

```bash
git rev-parse HEAD
git diff --check origin/master...HEAD
git diff --name-only origin/master...HEAD
dotnet --info
dotnet restore tests/CircuitWeave.P09.PassExecution/CircuitWeave.P09.PassExecution.csproj
dotnet run --project tests/CircuitWeave.P09.PassExecution/CircuitWeave.P09.PassExecution.csproj -c Release
dotnet restore tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj
dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj -c Release
dotnet run --project tests/CircuitWeave.EXT16.Optimization/CircuitWeave.EXT16.Optimization.csproj -c Release
```

Changed tests exercise: exact-input serial/parallel journal SHA and result;
cold/warm cache hits and correct child hashes; stale cache/tool/target/options
(the existing P09 and EXT16 suites); unknown/mismatched exact options;
replay-nondeterministic worker; mutable input/child attempts; refused semantic
mutation; rollback across *multiple* waves; changed ADD→SUB operation rejected
from accepted Coordinator while permitted only in research; cancellation and
timeout. P08's synthetic resolver/backend/ladder/gate and the P09 journal test
validator are **transport/negative-test doubles**, never proof providers.

**Authoring sandbox outcome (2026-11-19):** `dotnet --info` returned
`bash: dotnet: command not found` (exit 127). `git ls-remote` could not
resolve `github.com` in the local container. Therefore build/tests/native tools
and real source byte-for-byte capture are **NotRun**, not PASS. GitHub connector
was used to fetch the live master and create the Core-only diff/PR.

## Remaining blockers / downstream

- **CW-INT-06** frontend/HWIR producer integration has no independently
  established merged implementation or pass-eligible full CPU top.
- **CW-INT-08/09/10/11/12/13/15/16** remain separately gated: real CIRCT
  candidate emission, publication, Golden oracle, native simulation/formal/RTL
  equivalence, external receipts, target observation, FPGA and ASIC physical
  signoff. None can infer success from this journal or checksums.
- EXT16 native pin/CLI behavior, workspace symlink hardening, command output,
  real tool binary, and Golden source hash-before/after need clean-host jobs.
  No native execution is simulated or declared Passed here.
- Independent pass equivalence attestation and qualified module cache codec
  are missing. Without them, changed pass outputs are research-only. No
  HardwareBridge export changes or cross-repo PR were required in this slice.

References: [CW-INT-07 plan](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md),
[master plan](../roadmap/circuitweave/11_Compiler_Pipeline_Automation_Master_Plan.md),
[CircuitWeave plan PR #1](https://github.com/yuriyyak23/CircuitWeave/pull/1),
[HardwareBridge plan PR #4](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/4).
