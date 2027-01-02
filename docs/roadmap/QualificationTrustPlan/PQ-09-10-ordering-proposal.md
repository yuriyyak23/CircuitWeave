# PQ-09/10 · ordered event envelope proposal v1

**ID:** `PQ-09-10-ORDERED-ENVELOPE-PROPOSAL-v1`  
**Owner:** HB governance + independent observer (wire/capture/issuance); Core verifier (reader); Deployment/controller (G1 scope/pins).  
**Status:** `Proposed`; G1/G2 `NotRun`; no live capture or pass claimed.

## Revision basis and exact inputs

Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` from fresh handoff. Core and shared docs contain unrelated local changes; HB had no reported local changes. Preserve all.

Inputs: [QualificationTrustPlan queue](README.md), [updated PQ-09 checklist](PQ-09-capture-checklist.md), [PQ-10 observer contract](PQ-10-observer-contract.md), [PQ-09/10 coverage crosswalk](PQ-09-10-capture-crosswalk.md), [phase 03](03-deployment-capture.md), [reader recheck](../archive/QualificationTrustPlan/PQ-09-10-reader-recheck.md), fresh Core/HB and Studio handoffs. These are design references, not trusted evidence.

## Candidate reader-side representation

This model names fields and validation relationships only. Field encodings, numeric limits, canonical bytes and digest recurrence require explicit owner decisions before a wire can be frozen.

```text
EnvelopeHeader {
  schemaId, coverageProfileId, g1TupleId, attemptBindingRef,
  observerDeploymentRef, observerAdapterRef, observerKeyRef
}
ProcessRegistryEntry {
  processRef, attemptRef, osNamespace, pid, creationTime,
  parentProcessRef, containmentRef, observedStart, observedExit,
  collectionStatus
}
EventRecord {
  globalOrdinal, sourceRef, sourceSequence, eventClass,
  attemptRef, observedTime, processRef?, controlSourceRef?,
  payload, previousDigest?
}
ClosureReceipt {
  envelopeHeaderRef, g1TupleDigest, attemptBindingDigest,
  firstOrdinal, lastOrdinal, eventCount,
  processRegistryDigest, finalOrderedDigest,
  rawTraceLength, rawTraceSha256,
  perSourceLossGap, unavailableDeclarations,
  observerStart, observerStop, allRegisteredChildrenExited,
  signerKeyRef, signatureAlgorithm, signature
}
```

The `?` indicates an unresolved optionality decision, not a chosen wire rule. Process events must resolve to a unique process registry entry. Control events require an observer/collector identity from the approved deployment profile and must not invent a PID. Attempt references bind invocation/challenge/attempt and compiler input to G1 expected pins.

## Proposed ordering and digest checks

The owner chooses one merge point and defines when the global ordinal becomes immutable. Candidate checks: ordinal begins at the owner-selected origin, is unique and contiguous; each registered source has a source sequence with explicit reset and ordering rules; tie behavior is deterministic at the merge point. Timestamps are descriptive and cannot reconstruct missing order. Unknown sources, duplicate or missing ordinals, source gaps, unresolved ties, post-close records and arithmetic overflow refuse.

Digest inputs must bind the exact framed record bytes in accepted order, schema/profile identity, ordinal/source identity, and previous chain state if a chain is selected. The owner must specify whether final ordered digest, raw framed stream SHA, or both are present and how counts and framing relate. This proposal supplies no canonical grammar or recurrence. Existing Core per-process witness digest/end marker remains unchanged and is not the global digest.

## Proposed closure and unavailable/gap semantics

Observer starts before evaluator and Csc creation. The process registry covers evaluator, compiler and descendants, their parent/containment relationships, and collection health through each exit. Closure waits until every registered child exits and the final record/digest/length are fixed. If capture loss could hide a descendant or exit, closure is unconfirmed. Receipt signature binds G1 tuple, observer profile/key, same-attempt binding, process inventory, ordinal/count/digests, loss/gap/unavailable state and closure interval.

Missing process reference, unknown control source, late start, untracked/live child, missing/overflowed loss counter, nonzero loss, unexplained gap, unavailable required class, truncation, post-close event, stale/revoked key, invalid signature or any tuple/attempt/digest/count/length mismatch refuses with `Blocked`/`EvidenceUnavailable`. An unavailable required event cannot be reclassified later; only a pre-attempt exclusion bound to G1 may be out-of-scope.

## Owner decisions still open

- Exact schema/version and byte framing/canonicalization.
- Ordinal origin/type and authoritative merge point, source registry, sequence reset and tie rules.
- Process reference and control-source representation, namespace and PID-reuse rules.
- Digest domain/inputs/recurrence and relationship between chain digest and raw stream SHA.
- Loss/gap counters, unavailable taxonomy, closure proof for unseen/lost children, and post-close behavior.
- Receipt signature bytes, key custody, algorithm allowlist, freshness and revocation source.
- Resource caps and bounded streaming allocation behavior.

## Limits, outcomes and next pool

No new numeric bounds are selected. PQ-10 draft bounds remain proposals pending owner approval; current Core per-process reader limits are schema-specific and do not approve this envelope.

Read-only commands/outcome: `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` of queue/checklist/contract/crosswalk/phase/handoffs. Only this new document was created. No build, tests, restore, runtime, WinUI or graph operation. No trace, adapter, signature, fixture, approval, pin or verdict was created.

Evidence links are the design references listed above. Status: `Proposed / Blocked / EvidenceUnavailable`; G1/G2 `NotRun`. Blockers: owner decisions above, approved G1 tuple/independent pins, observer deployment/adapter/key custody/revocation and one original-attempt signed closure receipt. Next: owners resolve the field/ordering/closure decisions and provide the approved versioned inputs; Core then reviews reader acceptance criteria before any capture.
