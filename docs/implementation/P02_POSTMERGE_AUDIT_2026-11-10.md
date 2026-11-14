# P02 post-merge correctness audit and hardening — 2026-11-10

Repository: `yuriyyak23/CircuitWeave` only. Initial audit base:
`85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e` (`main`).
Original PR: https://github.com/yuriyyak23/CircuitWeave/pull/22
Merged as `b1b60b727a0839b94831aae747c2a9ea886aff0d`.
Original final P02 CI: https://github.com/yuriyyak23/CircuitWeave/actions/runs/42749962450
(**success**: path audit, restore, Release build, double smoke, old lock smoke).
This document audits *the merged source*, not just the PR description.

## Findings corrected in this PR

| ID / severity | Method and cause in merged P02 | Fix | Positive / negative / mutation acceptance |
|---|---|---|---|
| AUD-P02-01 / medium | `BindingResolutionRules.Resolve` dereferenced nested authoring DTOs before checking them. A direct programmatic malformed binding could throw `NullReferenceException` instead of an explainable refusal. | Refuse missing source, hardware, implementation, policy, signature list, ladder or evidence list with `HWB0310`. | Existing valid fixture remains admitted; missing Source/Policy mutations must return `Refused/HWB0310`. |
| AUD-P02-02 / high | `Resolve` accepted an external verifier result containing provider ID/version/binary even though the v0.2 binding had no provider digest pin. | Reject any provider metadata or binary in the supplied source-verification result as `HWB0307`. | Original extracted scalar fixture passes; injected provider ID and binary mutations refused. |
| AUD-P02-03 / medium | `Resolve` returned the caller's mutable `HwSourceClosure` reference unchanged. Later mutation could change the result or the lock writer's closure digest after validation. | Defensive read-only snapshots before verifier invocation, use distinct copy for verifier, snapshot returned owned closure/source signature/contract and nested binding lists. | Caller-owned body/metadata list changes and verifier-owned symbol parameter list changes must not mutate admitted result. |
| AUD-P02-04 / medium | Source/assembly/body and reference bytes had no resource ceiling; a malicious injected verifier could force unbounded hashing. Blank target names could pass if the injected target name was also blank. | Bounded source/body/reference/assembly sizes, max closure reference counts, nonblank target pins. | Oversized source and missing target refused. |
| AUD-P02-05 / medium | `BindingEvidenceRules.Evaluate` dereferenced malformed nested bindings and null evidence DTO entries before returning diagnostics. | Return stable `HWB0402` / `HWB0403` refusals; reject unexpected provider metadata/profile. | Missing source/policy and null evidence element refused without crash. |
| AUD-P02-06 / high (availability) | `Evaluate` copied reader-controlled payload and several raw byte artifacts *before* checking length. An oversized evidence packet could exhaust memory instead of returning a bounded diagnostic. | Inspect raw buffer lengths and deterministic input count **before** cloning; enforce clear per-artifact caps and `HWB0406`. | 8 MiB+1 payload and 129 deterministic inputs refused; valid four-stage fixture still admitted. |
| AUD-P02-07 / high (semantic soundness) | `Resolve` allowed missing v0.2 result-width/signedness/overflow/timing pins, unmatched input port widths versus C# parameter types, four-state ports and unpinned fault semantics. | Require exact scalar contract pins, one output matching the source return type, each integer input width supported by its source parameter type; refuse implicit trap/four-state semantics until INT-02. | Existing AddWord signed 64-bit output fixture retained; missing pins, wrong input width, trap and four-state mutations refused. |
| AUD-P02-08 / medium | Missing/null required ladder stage and injected packet stage could throw from dictionary lookup; unrecognized numeric proof enum or blank evidence IDs were insufficiently constrained. | Null-safe stage admission and explicit defined proof-level and evidence ID checks. | Null ladder/packet stage, blank ID and invalid enum mutations yield deterministic refusals. |
| AUD-P02-09 / medium (TOCTOU) | Gate accepted caller-owned mutable binding evidence, lock binding list, required-ladder and input lists. The injected reader could mutate collections after the lock digest was calculated. | Freeze binding, lock and all reference/input lists before processing or calling the verifier; do not share original buffers. | A reader clears caller binding/lock/evidence lists during verification; frozen snapshot retains exact accepted fixture. |
| AUD-P02-10 / medium | Cancellation requested during synchronous source verification could be ignored if the injected verifier returned without checking the token. | Explicitly check cancellation again after the verifier returns. | A deliberately cancellation-ignoring fixture verifier cannot yield `Admitted`. |

## Bounded profile

Only v0.2 `hwp-scalar-v1` extracted, source-owned *combinational* methods with explicit result width, signedness, overflow, latency=0, initiation interval=1, integer scalar input/return widths, exactly one output and no implicit four-state/fault semantics.
Authored scalar bindings are limited to 64 method parameters, 32 declared ladder
stages and 32 evidence records before any collection snapshot. Source verification:
maximum source 4 MiB, assembly 256 MiB,
primary body 4 MiB, each owned/reference artifact 16 MiB, at most 256
owned-body and 256 metadata digests. Evidence verification: maximum 32
mandatory stages, 128 deterministic inputs per packet, payload 8 MiB,
source 4 MiB, HWIR/RTL 32 MiB each, tool binary 256 MiB, canonical
manifest and lock 4 MiB each. Reader/verifier must enforce their own
bounded I/O/resource control; these checks prevent additional unbounded
copies *inside* the P02 evaluator but do not control external processes.

## Requirement → method → tests → gate

| Requirement | Methods | Positive | Negative/mutation | Gate |
|---|---|---|---|---|
| Exact source closure and immutable ownership | `Resolve`, `FreezeClosure`, `FreezeBinding`, `FreezeSymbol`, `FreezeContract` | Previously admitted fixture + immutability after list mutation | malformed source/policy; mutated helper/metadata; stale SHA | admitted only with qualified external source verifier |
| No unpinned provider/target | `Resolve`, `ValidClosure` | exact scalar contract and portable target | returned provider metadata or binary; empty target; oversized source | no v0.3 provider qualification inferred |
| Exact immutable evidence collection | `Evaluate`, `EvaluateDetailed` | original complete four-stage independently injected fixture | null source/policy/evidence/stages, invalid level, blank evidence ID, large payload/inputs | deterministic fail-closed refusal; no forged JSON PASS |
| Compatibility and determinism | existing P02 executable, existing v0.2 lock smoke | existing fixture deterministic replay, source/evidence snapshot during reader callbacks and canonical lock parity | all prior P02 negative/mutation cases retained; cancelled verifier | CI green required before merge |

## Run log / version evidence

Existing PR #22 final run #9: **PASS**, .NET SDK
`11.0.100-rc.2.26504.105`, MSBuild
`18.12.0-1.26504.105+820230c38` on Ubuntu x64 (from original
GitHub Actions logs). Audit environment has `git` but no local `dotnet`;
direct `git ls-remote` cannot resolve `github.com`. Therefore
local restore, build, run: **NOT RUN**.
New PR CI: **NOT RUN / pending** at authoring; only a real run linked in the
PR can establish green status. `dotnet test` remains not applicable because
this test project is a runnable console smoke. Full `CircuitWeave.slnx`
build: **NOT RUN**. Formal/equivalence/CIRCT/Icarus/Verilator: **NOT RUN**.

Reproduce on a pinned .NET 11 SDK:

```sh
dotnet restore tests/CircuitWeave.P02.BindingResolution/CircuitWeave.P02.BindingResolution.csproj
dotnet build tests/CircuitWeave.P02.BindingResolution/CircuitWeave.P02.BindingResolution.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P02.BindingResolution/CircuitWeave.P02.BindingResolution.csproj --no-build -c Release
dotnet run --project tests/CircuitWeave.P02.BindingResolution/CircuitWeave.P02.BindingResolution.csproj --no-build -c Release
dotnet restore tests/CircuitWeave.Bindings.Lock.Smoke/CircuitWeave.Bindings.Lock.Smoke.csproj
dotnet build tests/CircuitWeave.Bindings.Lock.Smoke/CircuitWeave.Bindings.Lock.Smoke.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.Bindings.Lock.Smoke/CircuitWeave.Bindings.Lock.Smoke.csproj --no-build -c Release
git diff --name-only origin/main...HEAD
```

## Limits / integration required / acceptance

This PR does **not** introduce Roslyn in Bindings, change
`ManifestModels`/`ManifestCodec`/`HardwareBindingLockCodec`, modify
the verification ladder core, or modify another repository. Provider digest,
manifest v0.3 rich temporal semantics, source/assembly material provenance
and a shared versioned lock source-closure contract require **INT-02**.
Real independent source/body/RTL/formal attestation and externally trusted
verifier enrollment require **INT-05**. The injected test doubles are not
proof producers. Digest+receipt fields from an untrusted verifier are not
cryptographic proof; the deployment owner must independently qualify the
verifier/reader and its provenance.

**GO only** for bounded fail-closed resolution/evidence API once its CI passes.
**NO-GO** for accepted RTL, complete Golden HybridCPU-v2 equivalence, skipped
mandatory stages, unverifiable tool binaries or self-declared PASS.
No auto-merge.
