# PQ-10 · observer coverage contract v2 (Proposed)

**ID:** `PQ-10-OBSERVER-COVERAGE-CONTRACT-v2`  
**Owner:** HB governance + named independent observer define coverage, adapter identity and receipt issuance; Core owns reader cross-check; Deployment/controller owns G1 tuple and independent expected pins; Host owns process containment inputs; security/key custodian owns observer-key custody and revocation evidence.  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`. This document defines a candidate reader-facing contract only. It grants no observer authority and does not claim implementation, capture or pass.

## Revision basis and exact inputs

CircuitWeave Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c` with unrelated local source change preserved in `SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` per handoff. Concurrent Core documents and HB source change are preserved.

Exact inputs: [QualificationTrustPlan queue](README.md), [phase 03 deployment/capture](03-deployment-capture.md), [phase 06 verdict](06-verdict.md), current [PQ-09/10 G2 reader acceptance checklist](PQ-09-10-g2-reader-acceptance.md), prior [PQ-10 observer contract](PQ-10-observer-contract.md), [PQ-09 capture checklist](PQ-09-capture-checklist.md), [typed G2 receipt field proposal](PQ-09-10-g2-receipt-field-proposal.md), [G2 field review](../archive/QualificationTrustPlan/PQ-09-10-g2-field-review.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md), [Studio](../RepairPlan/handoff-studio.md), and [Studio roadmap](../handoff-studio.md) handoffs. These are design references, not trusted evidence.

## Scope and attempt binding

One G2 evaluation covers one original Host attempt and one approved observer interval. Every event and receipt part must bind the same approved G1 tuple/profile, invocation, challenge, attempt, compiler input digest, subject, policy, canonical scope and independently issued expected pins. The observer and its adapter are identified by an approved deployment/configuration reference; the receipt signature is from an observer-authorized key distinct from the top-level Independent Verifier verdict signer.

The independent profile authority, tuple, pins, observer deployment, adapter, key custody/revocation input and same-attempt evidence are external dependencies. Receipt-declared fields cannot self-authorize them. A second attempt cannot repair an omission in the original attempt.

## Required G2 event classes

The following classes are required when included by the owner-approved coverage profile. The profile must enumerate required classes and any exclusions before the attempt, identify its authorized issuer/version/digest and bind to the G1 tuple. A producer-reported row is not independent observer evidence.

| Class | Candidate required content | Reader coverage condition |
|---|---|---|
| `process.lifecycle` | Stable process key, PID namespace, PID, creation identity, parent key, containment reference, start/exit, process-bound event ordinals, observer health through exit. | Evaluator, Csc and every descendant are accounted for. Complete inventory cannot be inferred from the set of observed rows alone. |
| `resolver.environment` | Resolver identity/version, SDK/root pins, approved environment digest, each resolution/read/refusal outcome and process/source identity. | Every required resolution and environment decision for the same attempt is accounted for. |
| `input.read` | Logical role, exact path identity, byte length, raw SHA-256, outcome, source sequence/global ordinal, process key. | All required source, project, config, reference, analyzer and generated-input reads are covered; missing read is not an empty read. |
| `analyzer.load` | Analyzer identity/version, path, assembly digest, load result, ordinal and process key. | Load result comes from independent observation; a compiler diagnostic or producer manifest alone is insufficient. |
| `generated.output` | Generator/output identity, path/role, exact length/digest, completion result and process key. | Zero-length output is an explicit observed event; absence is not zero output. |
| `callback.visit` | Callback family/target, Enter/Return phase, approved argument/result digest, process key and ordinal; explicit zero-visit result where the profile requires an observed target. | Required callback is directly observed or marked unavailable; timing/diagnostic inference does not count. |
| `cache.reuse` | Cache/table/node/entry identity, lookup, hit/miss, reuse source, process key and ordinal. | Every claimed reuse binds exact identity and direct observation; unexplained hit/miss is unavailable. |
| `trace.control` | Observer start/stop, collector/source identity and epoch, health, checkpoints, backpressure, loss/gap, unavailable declarations, closure and refusal. | Control records are part of the ordered stream; no control evidence may be appended after closure. |

## Candidate typed event and receipt fields

Names are illustrative, not frozen wire. An owner-approved version must decide exact types, encoding, optionality, bounds and field relationships.

**Event candidate:** `schemaId`, `coverageProfileId/digest`, `eventId`, `eventClass`, `globalOrdinal`, `sourceId`, `sourceEpochId`, `sourceSequence`, `observedTime` plus clock source/epoch, G1 tuple reference, invocation/challenge/attempt IDs, compiler input digest, process key where applicable, control-source identity where not process-bound, and class-specific payload.

**Closure receipt candidate:** receipt schema/kind/cardinality profile; coverage profile/version/digest; G1 tuple and all same-attempt bindings; observer deployment/adapter/config/source identity; interval ID, start/stop boundary and lease status; required/excluded class inventory and result/range for each class; source checkpoints and loss/gap/unavailable records; process registry digest/count and resolved child closure state; first/last global ordinal and event count; canonicalization/digest profile; raw trace length/SHA and final ordered digest; immutable references/digests for exact event bytes and manifests; closure state/reason; observer signer/key/algorithm, custody reference, current revocation evidence/freshness and signature over exact canonical receipt bytes.

For split receipt models, a final closure receipt must bind the exact approved part set, each part ID/kind/class/interval/range/receipt digest, expected and received cardinality, deterministic order, no duplicates/reuse, no holes/overlaps, and final global counts/digest. Part receipts alone cannot establish complete G2 closure. Aggregate vs split cardinality is not selected in this document.

## Ordered digest, interval and process closure

The reader must validate the exact owner-approved byte framing and canonicalization, merge point, ordinal origin/type, source registration, source sequence/reset and tie rules, digest domain/recurrence, and relation between raw stream SHA and ordered digest. It must recompute from exact resolved bytes. Timestamps cannot reconstruct missing order. Duplicate/replayed ordinal, source gap, unresolved tie, overflow, reorder, post-close event or count/length/digest disagreement refuses positive G2.

The observer interval starts before evaluator and Csc creation and ends only after evaluator/compiler and all registered descendants exit. Reader verifies the boundary against process events, trusted clock/epoch semantics, source health and lease state. `closed=true`, `allRegisteredChildrenExited=true`, `lossState=zero` and `ordinalContiguous=true` are claims; they are not proof. Interval and process completeness must be independently derivable from signed exact event bytes, the authorized coverage profile and independently validated Host/Deployment process-source evidence. If unseen-child absence, source continuity or closure cannot be proven, retain `EvidenceUnavailable`.

## Unavailable, loss and gap taxonomy

Each required but unobservable class must have a signed control declaration with class, reason, source, affected identity/range and closure impact. Candidate stable reasons: `api-unavailable`, `adapter-not-loaded`, `permission-denied`, `unsupported-runtime`, `source-not-exposed`, `process-key-unavailable`, `budget-exhausted`, `observer-fault`. Owners must approve/extend this set and define whether each reason makes closure impossible.

For each registered source, preserve start/end sequence checkpoints, observed count, loss count, gap count, backpressure and collector health. Missing, unknown, overflowed or reset-ambiguous counter is not zero. Required complete G2 needs zero loss and no unexplained gap. An event class can be `OutOfScope` only if excluded before the attempt by an authorized profile bound to G1. Discovering unavailability during capture cannot retroactively exclude the class.

## Proposed limits

Limits remain proposals and do not show they were exercised. PQ-10 v1 draft candidates are: 1,000,000 events; 64 MiB total raw trace; 1 MiB encoded event; 8,192 process keys; 65,536 `input.read` records; 65,536 `generated.output` records; 16,384 analyzer loads; 1,024 callback families; 256 MiB referenced artifacts; 64 KiB receipt. Owners must approve exact per-field/count semantics, parser allocation strategy and profile digest. Reject before unbounded allocation; overflow, truncation or unknown numeric encoding refuses. G1 profile may tighten only; widening requires a new version and digest. No value is approved by this document.

## Reader refusal and terminal status rules

1. **Profile/authority:** absent, unknown or stale independently authorized profile → acceptance `Blocked`; attempted G2 `EvidenceUnavailable`; verdict `Incomplete`/`Blocked`. Unauthorized/malformed authority binding → `Refused`. Receipt cannot authorize its own profile.
2. **Exact bytes/signature/key:** resolve exact bytes and verify signature over exact canonical receipt bytes. Invalid signature, unauthorized key, digest mismatch, malformed bytes or tampering → `Refused`; unavailable/stale current revocation evidence → `Blocked`/`EvidenceUnavailable`. Verdict signer is not an observer signer substitute.
3. **Cardinality/partial delivery:** enforce the selected versioned model exactly. Missing receipt/part/manifest/event bytes → `EvidenceUnavailable` and verdict `Incomplete`/`Blocked`; duplicate/reused/extra/malformed part or cross-part binding mismatch → `Refused`. A valid subset never passes.
4. **Attempt/pins:** missing independent tuple/pins → `Blocked`; mismatch or replay across tuple/invocation/challenge/attempt/input/subject/policy/scope → `Refused`. No second attempt repair.
5. **Coverage/order/tree/loss:** missing required class, unavailable required event, unverified interval/process completeness, missing counter, nonzero loss, unexplained gap, duplicate/reordered ordinal or unconfirmed child exit → G2 `EvidenceUnavailable`; verdict `Incomplete`/`Blocked`. Authenticated verified failure may become `Rejected` only under the independent verifier policy.
6. **Positive mapping:** G2 may be `Matched` only after every required class is matched, every approved exclusion is explicit, exact bytes and all signatures validate, all same-attempt pins agree, zero-loss closure is derived, and no evidence reference is missing/unconsumed. No summary boolean or producer claim can create `Passed`.

`Refused`, `EvidenceUnavailable`, `Blocked`, `Incomplete` and authenticated `Rejected` remain distinct. PQ-17/20 v1 currently has only generic evidence `digest`/`receiptDigest`, same-attempt references and G2 row `status/evidenceIds/reasonCode`; it lacks typed G2 profile authority, cardinality, event bytes/order, interval/process closure, loss/gap and nested observer signature/key validation. The generic references are not sufficient for G2 pass. A versioned external contract must be normatively bound and fully enforced or schema evolution is required. No schema change is made here.

## Activation gate and current blockers

Reader acceptance is blocked pending owner-approved profile authority, typed receipt fields/cardinality, exact framing/digest recurrence, bounds, independent fixtures and a bounded Core reader. Live G2 additionally requires approved G1 tuple, independent pins, named deployed observer adapter, same-attempt ExpectedContext, observer key custody/revocation evidence, exhaustive process closure and one original-attempt signed receipt. None is created or asserted here.

**Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` of exact inputs above. Only this new contract file is owned. No tests, build, restore, runtime, WinUI or graph operation. No trace, adapter, signature, fixture, approval, pin or verdict was created. **Evidence links:** design references above only. **Status:** contract `Proposed`/`Blocked`/`EvidenceUnavailable`; G1/G2 `NotRun`. **Next pool:** owners resolve profile authority and aggregate/split cardinality, supply G1 tuple/pins and observer/key inputs, then Core reviews the bounded reader against independent fixtures before capture.
