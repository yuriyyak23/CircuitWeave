# P02 — exact binding resolution and independently linked evidence gate

Status: draft implementation; **candidate binding resolution only**, not accepted RTL and not
a claim of Golden CPU equivalence. Base: `main` at
`4119439cbab0836d0452a81becd530c663b81887` (2026-11-10).
Branch: `feat/cw-p02-resolver-evidence-gate`. No change to P01 files.

## Scope and contract

- `Resolvers.cs`: preserves all public v0.2 interfaces and method signatures.
  `HardwareBindingResolver` has optional `IIndependentBindingSourceVerifier` injection;
  without it, `Resolve` returns `Refused/HWB0301`. The returned source, contract and
  owned closure are not synthesized from a selector.
- `Resolution/BindingResolutionRules.cs`: checks repository, 40-character commit,
  path, exact assembly/type/member/kind/parameter order/return/generic arity,
  canonical v0.2 Roslyn method fingerprint, UTF-8 source-tree digest,
  nonempty actual owned body bytes, independently read primary-assembly bytes and
  all owned-body/metadata-reference SHA-256 digests. Keeps owned bodies in
  `BindingResolutionResult.OwnedSourceClosure`. Only extracted scalar combinational
  methods (`hwp-scalar-v1`) are currently admitted. Invalid/unknown
  clocked/memory/IP/provider requests are refused, never heuristically lowered.
- `Resolution/BindingResolutionDigests.cs`: reproduces the v0.2 canonical target,
  semantic-contract and implementation hash domains without changing the lock codec
  or introducing a Roslyn dependency in Bindings. The method-symbol fingerprint
  matches the existing v0.2 exact-method fingerprint field order and prefix.
- `Resolution/BindingEvidenceRules.cs`: requires a *distinct* reader and independent
  verifier, reads exact raw bytes, checks SHA-256 and `evidence/sha256/<digest>` path,
  exact lock/source/HWIR/RTL/toolchain/target/manifest/semantic/implementation pins,
  a pinned tool binary SHA-256 and version, deterministic input hashes and provenance.
  Every required ladder stage needs a distinct verified receipt bound to the bytes,
  stage, target, lock, tool and version. A raw `PASS` string is not an attestation.
- `HardwareBindingEvidenceGate.EvaluateDetailed` adds deterministic
  `BindingEvidenceGateResult` diagnostics; original `Evaluate` returns the verdict
  unchanged. No gate signs, creates receipts, promotes manifest status, synthesizes
  RTL, or infers functional/temporal equivalence.

The **external source verifier** is responsible for proving that the provided source
fragment is the actual compiled method body, all dependencies are source-owned and
the returned typed contract corresponds to the symbol. Byte presence and SHA alone
do not prove that relation. The **external evidence verifier** is responsible for
actually executing/reviewing stage-appropriate verification independently from the
RTL producer; no built-in JSON field is trusted as a PASS. The dependency-injected
test doubles only validate refusal mechanics, not independent CPU or RTL proof.

## Requirement → implementation → tests → gate

| Requirement/method | Implementation | Positive test | Negative/mutation test | Gate |
|---|---|---|---|---|
| `HardwareBindingResolver.Resolve`: exact source identity | full equality + current Roslyn SHA domains | fixture symbol round-trip | wrong assembly, arity, parameters, source SHA | admitted only with external verifier and exact pins |
| `Resolve`: owned source/body/assembly closure | raw SHA-256 of source/assembly/body/owned+metadata refs | injected owned helper preserved | no body, assembly mutation, duplicate/missing owned refs | missing/changed closure refused |
| `Resolve`: semantic+target+provider | typed ports/timing/overflow/faults and target/toolchain digest | scalar combinational contract hash equals lock | wrong timing, target/toolchain, unqualified provider, memory | unsupported temporal/IP profile refused |
| `HardwareBindingEvidenceGate.Evaluate` | delegates to independently checked detailed gate | complete injected ledger, repeat | absent verifier, stale lock/source/tool/target | `Admitted` means linked receipts **only** |
| `EvaluateDetailed`: bytes/provenance | immutable content address, tool version/digest, all pinned inputs | exact payload and deterministic stage replay | forged PASS bytes, path traversal, skipped tool/version | no content integrity → refusal |
| `EvaluateDetailed`: mandatory ladder | distinct receipts per listed stage, minimum proof level | four fixture stages | duplicated/missing stage, unreadable artifact, no attestation | no partial or shape-only promotion |
| `BindingResolutionDigests` | v0.2 canonical JSON + exact method hash | digest parity with untouched lock codec | stale mutation causes refusal | no v0.3 assumptions |

Supported stage identifiers: `exact-identity` (SyntaxOnly), `golden-vectors`
(Functional), `rtl-simulation` (Functional), `negative-refusal` (SyntaxOnly),
`state-transition-contract` (CycleAccurate), `cycle-differential`
(CycleAccurate), `formal-equivalence` (Functional) and `architectural-retire`
(Architectural). Labels represent minimum *claimed level* only and do not turn
vectors, RTL simulation or synthesis into formal proof. Unknown mandatory stages
refuse with `HWB0410` until explicitly qualified.

## Stable diagnostics

| Code | Meaning |
|---|---|
| HWB0301 | missing independent source verifier |
| HWB0302 | missing/stale owned body or closure |
| HWB0303 | exact source/symbol identity mismatch |
| HWB0304 | stale source/assembly/body SHA-256 |
| HWB0305 | typed semantic contract mismatch |
| HWB0306 | target/profile/toolchain mismatch |
| HWB0307 | unqualified provider |
| HWB0308 | unsupported extracted hardware profile |
| HWB0309 | source verifier failure |
| HWB0401 | missing distinct independent evidence reader/verifier |
| HWB0402 | malformed/stale lock or binding |
| HWB0403 | duplicate/missing evidence references |
| HWB0404 | missing or insufficient mandatory ladder stage |
| HWB0405 | source/HWIR/RTL/tool/target/lock/manifest/semantic pin mismatch |
| HWB0406 | invalid raw bytes/content-addressed path |
| HWB0407 | absent origin or tool/version/digest |
| HWB0408 | independent verifier did not attest exact artifact |
| HWB0409 | injected reader/verifier failure |
| HWB0410 | unknown mandatory ladder stage |

## Reproducible commands / run log

Local runner was checked: `git` exists; `dotnet` is **not installed** and
network DNS for GitHub is unavailable in the execution container. GitHub API
connector was used to inspect fresh `main`, open PRs and exact DTO signatures,
and to create the isolated branch/commits. **Local `dotnet restore/build/run`:
NOT RUN.** Full `dotnet build CircuitWeave.slnx`: **NOT RUN**.
Formal/CIRCT/Icarus/Verilator/equivalence: **NOT RUN**.
No test PASS should be inferred from file creation.

The dedicated GitHub workflow `.github/workflows/cw-p02-binding-resolution.yml`
has explicit commands:

```sh
dotnet --info
dotnet restore tests/CircuitWeave.P02.BindingResolution/CircuitWeave.P02.BindingResolution.csproj
dotnet build tests/CircuitWeave.P02.BindingResolution/CircuitWeave.P02.BindingResolution.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P02.BindingResolution/CircuitWeave.P02.BindingResolution.csproj --no-build -c Release
# repeat the same run for deterministic replay
dotnet restore tests/CircuitWeave.Bindings.Lock.Smoke/CircuitWeave.Bindings.Lock.Smoke.csproj
dotnet build tests/CircuitWeave.Bindings.Lock.Smoke/CircuitWeave.Bindings.Lock.Smoke.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.Bindings.Lock.Smoke/CircuitWeave.Bindings.Lock.Smoke.csproj --no-build -c Release
git diff --name-only origin/main...HEAD
```

The P02 test project is a runnable console smoke, **not** an xUnit/NUnit
test runner; `dotnet test` is not applicable to that project. Report real
GitHub run IDs, SDK versions and outputs from CI when they become available;
absence of a run is `NOT RUN`, not green.

## Deferred integration gates / Go-No-Go

- **INT-02 (P01+P02):** v0.3 ports, body digest as a lock field,
  provider qualification and common canonical digest code cannot be imported
  from another unmerged PXX. Need a separate serial integration PR after P01.
- **INT-05 (P02+P06+P07):** wire a trusted, independent provenance/attestation
  reader and an actual verification ladder. v0.2 `HwEvidenceReference` lacks
  target/lock/stage/path fields; this package uses an external typed envelope and
  refuses when it is absent.
- **GO (conditional):** exact injected resolution and independently attested
  evidence references, subject to actual CI execution and external verifier
  qualification.
- **NO-GO:** accepted RTL, formal equivalence, complete Golden HybridCPU-v2,
  clocked/memory/external IP admission, unsigned or self-issued attestations.
  Even passing host build, AST projection or RTL simulation is not equivalence.

No changes or pull requests in HybridCPU-v2 or CircuitWeave-Studio.
