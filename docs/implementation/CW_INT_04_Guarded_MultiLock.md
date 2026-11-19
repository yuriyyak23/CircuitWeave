# CW-INT-04 — guarded multi-binding lock slice (P0, partial / NO-GO)

**Owner:** CircuitWeave Core Bindings (P02); target branch `master`.
**Initial review base:** `555672232e46cb4e8b157e2d1b1db1e873c4194e` (2026-11-19).
**Plan:** [CW-INT-04 backlog](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md) and [master plan PR #1](https://github.com/yuriyyak23/CircuitWeave/pull/1).

## Scope of this guarded slice

This PR adds a bounded batch path to **the existing** `HardwareBindingResolver`
(`ResolveAll` delegates to `Resolve` on **every** manifest entry), and an
explicit version discriminator for the canonical *source/contract snapshot* lock:

| Profile | Manifest | Lock | Bindings | Meaning |
| --- | --- | --- | --- | --- |
| `hwp-scalar-v1` | `hwbindings/v0.2` | `hwbindings.lock/v0.1` | exactly 1 | existing compatibility; no implicit multi |
| `hwp-scalar-multi-v1` | `hwbindings/v0.2` | `hwbindings.lock/v0.3` | 2..128 | **new, opt-in**, snapshot only; not independent RTL evidence |
| P01 hardware authoring v0.3 | `hwbindings/v0.3` | `hwbindings.lock/v0.2` | separate | **unqualified**, unchanged; not a semantic lock |

The shared writer deterministically derives **all** bindings and the full
closure collection, exact source symbol, per-binding semantic and implementation
digests, target and toolchain pins. `RequireCurrent` calls `Create` again
from live resolution inputs, rejecting selected-ID-only and hidden extra bindings.
Its stable `StaleLock` diagnostic is `HWB0206`.
New typed diagnostics: `HWB0208` for wrong/implicit profile or count, `HWB0209`
for duplicate source symbol, binding ID (including case-fold collisions), or module.

Additional refusal rules: a source-body reference cannot also be metadata-only
or equal the primary assembly; all reference lists must be unique. A multi-lock
cannot be produced for a disallowed module, unadmitted resolution, wrong target,
wrong language profile, duplicate module/symbol or incomplete collection.

**Security boundary:** these lock bytes are not verification receipts.
`ResolveAll` uses the same injected `IIndependentBindingSourceVerifier` that
legacy P02 uses. Without one, each result is `Refused` and no lock can be
constructed. This is not a new resolver, registry, evidence gate or executable
pipeline. Synthetic smoke fixtures deliberately bypass production Roslyn
attestation and are **not** evidence of Golden/RTL equivalence.

## Migration

1. Preserve old `hwp-scalar-v1` manifest and singleton `lock/v0.1` for
   existing accepted scalar workflows; do not convert an existing lock in place.
2. Opt in through the *manifest toolchain profile* and **each binding's**
   `policy.languageProfile = hwp-scalar-multi-v1`, with 2..128 uniquely named
   scalar entries. This profile is for a multi-source snapshot, not multi-module
   RTL emission.
3. Supply a current `HwSourceClosure` for **every** binding ID to
   `HardwareBindingResolver.ResolveAll`. Rejected/missing/extra closures
   cannot be skipped. Pass all results to the existing
   `HardwareBindingLockWriter.CreateLock`, then replay with
   `HardwareBindingLockCodec.RequireCurrent` using the *entire* set.
4. Any source, source symbol, owned/metadata role, manifest, SDK, profile or
   target change invalidates the previous canonical lock. Do not copy digests
   from bridge labels or partial selected binding IDs.

## Explicit unfinished gates (NO-GO for CW-INT-04 completion)

- **Blocked — CW-INT-03:** independent Core-side ingest of current live Bridge
  source bytes, reproducible compiler input index, PDB, PE, Csc options,
  metadata references and source-owned body graph; no proof that Bridge v1
  source claims can be used as independent compiler inputs.
- **Blocked — independent verifier implementation:** the SPI exists, but there
  is no production implementation yet that re-emits primary PE/PDB from
  independently captured source/Csc closure, resolves exact overloaded and
  generic symbols, checks owned body and verifies semantic identity.
  The new batch path **cannot** qualify or admit a source without this verifier.
  The current scalar resolver still rejects generic specializations.
- **Blocked — inter-module call edges:** manifest v0.2 has no admitted
  link/port/clock/memory graph; a common source assembly digest is not proof of
  module wiring. Do not infer link closure from a list of IDs. Multi-module RTL
  compilation/verification requires a separately versioned edge contract and
  independent Roslyn-derived graph, with CW-INT-05 and CW-INT-06.
- **Blocked — accepted-path orchestration:** the current
  `HardwareCompilationCoordinator.CompileAsync` intentionally requires a
  singleton matching manifest/lock. It cannot independently re-derive the
  entire batch given its current single-binding request DTO. Do **not** weaken
  that guard until a full-set proof-bearing request is implemented.
- **Blocked — independent evidence / RTL / P&R:** P06/P02 independent
  ladder/evidence and Physical signoff are not supplied by this lock.
  `HardwareBindingEvidenceGate` remains scalar-only and will not promote the
  new profile. Candidate, NotRun and report-only remain unqualified.
- **NotRun:** live Golden/HybridCPU capture, full Roslyn/PE/PDB re-emission,
  hardware semantic qualification, verified ToolBridge executable pins,
  symlink race checks, FPGA/ASIC tools and cross-repo clean-host runtime.
  No files in HybridCPU-v2 or HardwareBridge were modified.

## Suggested regression commands and interpretation

```sh
dotnet --info
dotnet restore CircuitWeave.slnx
dotnet build CircuitWeave.slnx -c Release --no-restore
dotnet run -c Release --project tests/CircuitWeave.Bindings.Lock.Smoke
dotnet run -c Release --project tests/CircuitWeave.P02.BindingResolution
dotnet run -c Release --project tests/CircuitWeave.P08.Orchestration
git diff --name-only origin/master...HEAD
git status --short
```

The lock smoke includes positive canonical v0.3 replay; hidden extra or absent
binding, wrong profile/version, case-confusable IDs, duplicate module/symbol,
metadata-only assembly substitution, SDK/target/source/generic mutation,
unconfigured independent resolver and cancellation negatives. P02/P08 are
regression controls, not a certificate of native tool runs.

**QA honesty:** the implementing environment has no `dotnet` executable
(exit 127 on shell invocation). No local .NET tests were run; these commands
must pass on a clean .NET 11 runner before this PR is eligible for merge.
There is no fake green substitute for a missing prerequisite.

**Related open implementation work:** [CW-INT-01 PR #4](https://github.com/yuriyyak23/CircuitWeave/pull/4)
(CI baseline), [CW-INT-02 PR #2](https://github.com/yuriyyak23/CircuitWeave/pull/2)
(portable Bridge dependency), [CW-INT-03 PR #3](https://github.com/yuriyyak23/CircuitWeave/pull/3)
(strict Bridge ingest). These are open PRs, not merged proof or current
production source qualification. [HardwareBridge plan PR #4](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/4)
is planning only and does not qualify a source capture.
