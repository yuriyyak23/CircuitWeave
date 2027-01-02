# PQ-09/10 · versioned G2 receipt field proposal

**ID:** `PQ-09-10-G2-RECEIPT-FIELDS-v1`  
**Owner:** HB governance + named independent observer define receipt/coverage; Core owns reader acceptance; Deployment/controller and Host own G1, attempt and process closure; security/key custodian owns observer signer validation; Independent Verifier + schema owner own verdict mapping.  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`. Candidate vocabulary and cardinalities below are not an approved wire and do not modify PQ-17/20 schema.

## Revision basis and exact inputs

Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c` with unrelated local source change preserved; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` per handoff. Concurrent Core docs and HB source change are preserved.

Inputs: [receipt model decision](PQ-09-10-receipt-model-decision.md), [G2 receipt proposal](PQ-09-10-g2-receipt-proposal.md), [receipt scenarios](PQ-09-10-receipt-scenarios.md), [verdict closure map](PQ-09-10-verdict-closure-map.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [PQ-17/20 review](../archive/QualificationTrustPlan/PQ-17-20-verdict-review.md), [PQ-09 checklist](PQ-09-capture-checklist.md), [PQ-10 contract](PQ-10-observer-contract.md), [phase 03](03-deployment-capture.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md), [Studio](../RepairPlan/handoff-studio.md), [Studio roadmap](../handoff-studio.md) handoffs. These are design references, not trust evidence.

## Proposed typed field groups

Field names are illustrative. Owner decisions must choose exact names, types, canonical encoding, required/optional rules, bounds and versioning. No numeric bounds are selected here.

| Group | Candidate typed fields (all Proposed) | Binding/refusal invariant |
|---|---|---|
| Envelope/version and cardinality | `receiptSchemaId`, `coverageProfileId`, `coverageProfileDigest`, `receiptKind` (`aggregate`, `class-part`, `interval-part`, `final-closure`), `cardinalityProfileId`, `receiptId`, optional `partId` | Unknown schema/profile/kind or cardinality inconsistent with approved profile refuses. No implicit hybrid. |
| G1 + same attempt | `g1TupleId`, `g1TupleDigest`, `invocationId`, `challengeId`, `attemptId`, `compilerInputDigest`, `subjectDigest`, `policyDigest`, `scopeDigest`, `expectedPinsDigest` | Every receipt and part binds the same approved tuple and original attempt. Cross-attempt or pin mismatch refuses; another run cannot fill a gap. |
| Observer identity | `observerDeploymentId`, `observerAdapterId`, `observerAdapterVersion`, `observerConfigDigest`, `collectorSourceId`, `sourceEpochId` | Source/control identity is explicit; process-bound records additionally resolve a process key. Do not invent a PID for control events. Unknown or unapproved source refuses. |
| Interval | `intervalId`, `startBoundary`, `stopBoundary`, `clockSourceId`, `clockEpochId`, `leaseStateAtStart`, `leaseStateAtClose`, `postCloseEventCount` | Start proof precedes evaluator/Csc creation; stop follows evaluator/compiler/descendant exit; no post-close event. Ambiguous clock reset or boundary leaves closure unconfirmed. |
| Process registry | `processRegistryDigest`, `processCount`, `processes[]` entries with `processKey`, `pidNamespace`, `pid`, `creationIdentity`, `parentProcessKey`, `containmentRef`, `startOrdinal`, `exitOrdinal`, `exitObserved`, `collectionHealthyThroughExit` | Unique stable key, valid parent/containment, all required starts/exits and observer health. Lost observation that could hide a child refuses closure. Exact child completeness proof needs Host/Deployment owner definition. |
| Event-class inventory | `requiredClassIds[]`, `excludedClassIds[]` with `reasonCode`, `exclusionAuthorityRef`, `classCoverage[]` entries `{classId, result, firstOrdinal, lastOrdinal, eventCount, unavailableReason?, affectedRange?}` | Every required class has exactly one class result or profile-defined coverage partition. `OutOfScope` only if pre-attempt exclusion is bound to G1/profile. Required `Missing`/`Unavailable` never passes. |
| Global order | `orderingProfileId`, `sourceCheckpoints[]` `{sourceId, firstSequence, lastSequence, observedCount, lossCount, gapCount}`, `firstGlobalOrdinal`, `lastGlobalOrdinal`, `globalEventCount`, `ordinalContiguous`, `mergeClosed` | Ordinals and source sequences satisfy approved merge profile; duplicate, replay, reorder, gap, overflow or unresolved tie fails. Timestamps cannot reconstruct order. |
| Digest and exact bytes | `canonicalizationProfileId`, `digestProfileId`, `rawTraceLength`, `rawTraceSha256`, `orderedDigest`, `processRegistryDigest`, optional `partManifestDigest` | Recompute against exact immutable bytes; count/range/length/raw SHA/ordered digest agree. Digest domain and recurrence remain owner decisions. |
| Loss/unavailable/closure | `lossState`, `unavailableRecords[]` `{classId, reasonCode, sourceId, affectedRange, closureImpact}`, `gapState`, `allRequiredSourcesClosed`, `allRegisteredChildrenExited`, `closureState`, `closureReasonCode` | Missing/overflowed counters, nonzero loss, unexplained gap, required unavailable class, live child, incomplete source or unconfirmed closure prevents G2 positive status. |
| Observer signature/key | `observerSignerId`, `observerKeyId`, `signatureAlgorithm`, `keyCustodyRef`, `revocationEvidenceRef`, `revocationCheckedAt`, `signatureBytes`, `signedReceiptDigest` | Signature covers exact canonical receipt bytes and all closure bindings; key authorization and current revocation evidence are checked independently. This is separate from verdict signer. |
| Final closure parts (split model only) | `parts[]` entries `{partId, receiptId, receiptDigest, receiptKind, classIds[], intervalId, firstOrdinal, lastOrdinal, eventCount}`; `expectedPartCount`, `receivedPartCount`, `partsOrdered`, `noPartOverlapOrGap` | Exactly the approved set, each part exactly once, deterministic ordering, no missing/extra/duplicate/reused part; final receipt binds all part digests and global closure. |

The candidate names do not assert that every field must be duplicated in the verdict. The verdict may reference a signed immutable receipt/manifest only if its version and digest are normatively bound and the reader resolves and validates every required field.

## Cardinality alternatives

| Model | Proposed exact cardinality | Receipt field use | Main reader obligations |
|---|---|---|---|
| Aggregate | Exactly one `aggregate` observer-signed closure receipt per G2 evidence item, for one original attempt and one continuous interval. It carries the complete class inventory, process registry, source checkpoints, closure and final digest, or exact digests to immutable resolvable objects. | No `parts[]` required. If trace/process/class data are external, receipt includes their count, length/digest, media/profile and resolver identity. | Verify all objects resolve, complete coverage is exhaustive, and signature binds the exact closure statement and resolved digests. |
| Split | Profile fixes required class/interval set and exact per-set cardinality. Each part is a signed `class-part` or `interval-part`; exactly one signed `final-closure` receipt binds the ordered, exhaustive `parts[]` manifest, process tree, global ordering/digest, counters and closure. | Part IDs/digests and ranges appear in final `parts[]`; no part is itself final G2 closure. | Check exact expected set/count, no holes/overlaps/duplicates/reuse, common same-attempt bindings, each signature, and final receipt’s global digest/closure assertions. |

Neither model is selected. Unknown/extra/duplicate evidence refs refuse; missing required refs yield G2 `EvidenceUnavailable`/`Blocked` and verdict `Incomplete`/`Blocked`. Invalid or unauthorized bytes/signature yield `Refused`. `Rejected` is only an authenticated, verified failed check.

## PQ-17/20 v1 incompatibility

V1 can syntactically point G2 at one opaque evidence/receipt reference or several references via `rows[G2].evidenceIds`; its generic evidence fields bind attempt, invocation, claim, subject, policy, scope, source and limits digests. It does not define the typed fields above, aggregate-vs-split cardinality, part ordering/reuse, class/interval mapping, raw/ordered digest domains, process registry, loss/gaps, observer identity/key/revocation, or a nested observer signature. The top-level `signer` is the Independent Verifier and cannot be treated as observer authentication.

Therefore this proposal is not representable as a validated G2 contract in v1. A versioned external G2 receipt/profile may be referenced by v1 only if an owner-approved normative binding defines the entire typed contract, exact cardinality and reader obligations; otherwise schema evolution is required. No schema change is made here.

## Limits, commands, evidence and next pool

PQ-10 caps remain `Proposed`; field groups require owners to define bounded lengths/counts and reject-before-allocation behavior. Independent fixtures are required for exact bytes, identity joins, ordering, each cardinality, partial delivery, replay, signature/revocation and closure refusal before `ReaderReady`. Live G2 further requires approved G1 tuple/pins, observer deployment/adapter, key custody/revocation evidence and one original-attempt signed receipt package.

Read-only commands/outcome: `git rev-parse HEAD`, scoped `git status --short`, and `Get-Content` of exact inputs above. Only this new file is owned. No tests, restore, build, runtime, WinUI or graph operation; no trace, signature, fixture, approval, pin or verdict was created. Evidence links above are design references only.

**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`. **Blockers:** owner approval of schema/profile/cardinality and fields; G1 tuple and expected pins; observer deployment/adapter; process closure and loss evidence; observer key custody/revocation; independent fixtures; same-attempt signed receipt. **Next pool:** schema/Independent Verifier owners choose a versioned external receipt contract vs schema evolution and exact cardinality; observer/Deployment/Host/security settle fields; Core reviews bounded reader behavior against independent fixtures.
