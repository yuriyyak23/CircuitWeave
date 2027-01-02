# PQ-09 → PQ-10 capture coverage crosswalk

**ID:** `PQ-09-10-COVERAGE-CROSSWALK-v1`  
**Owner:** HB observer governance + independent observer; Core verifier owns reader mapping. Deployment/controller owns G1 tuple and expected pins.  
**Status:** `Proposed`; live capture `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`.

## Revision basis and inputs

CircuitWeave Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` from the fresh handoff. Core has other local modifications and concurrent QualificationTrustPlan files; HB has no reported working changes. They are preserved.

Exact inputs: [PQ-09 capture checklist](PQ-09-capture-checklist.md) including the 2026-12-27 refresh; [PQ-10 observer contract](PQ-10-observer-contract.md) including v1.1 appendix; [phase 03 deployment/capture](03-deployment-capture.md); [Core reader recheck](../archive/QualificationTrustPlan/PQ-09-10-reader-recheck.md); current Core/HB and Studio handoff tails. These are design/source references, not captured evidence.

## Coverage mapping

| PQ-10 class / fields | PQ-09 checklist evidence | Owner | Proposed bound | Refusal condition |
|---|---|---|---|---|
| `process.lifecycle`: evaluator/Csc keys, creation, parent/job/LPAC, child start/exit | Required inputs 5; capture steps 2 and 4; refresh rows Process identity and Observer boundary | Observer + Host/Deployment | Processes ≤8,192 in PQ-10 draft; current Core reader has narrower per-artifact limits, not global approval | Missing key/time, PID reuse ambiguity, untracked child, lifetime/parent mismatch, late observer start, child not terminated before close |
| `resolver.environment`: resolver identity, SDK/root, env allow-list, decisions | Inputs 4 and 6; refresh Resolver/environment; capture steps 1–3 | HB observer + Deployment | Event ≤1 MiB and trace ≤64 MiB proposed | Missing required resolution/read, changed pin or unbound decision |
| `input.read`: role/path/length/SHA/outcome | Inputs 4 and 6; refresh Inputs/reads; capture steps 3 and 5 | Observer + Core cross-check | 65,536 input reads; event/stream caps are proposed | Missing required read, length/SHA mismatch, unresolved process/attempt binding |
| `analyzer.load`: identity/version/path/SHA/result | Inputs 7; refresh Analyzer/generator; capture step 3 | Observer; Core checks mapping | 16,384 loads proposed | Missing load result, mismatch, or compiler-only report where independent load evidence is required |
| `generated.output`: generator/output identity, path, length/SHA/completion; explicit empty output | Inputs 4 and 7; refresh Inputs/reads and Analyzer/generator | Observer + Core | 65,536 outputs proposed | Omitted required output, digest/length mismatch; absence cannot be interpreted as zero bytes |
| `callback.visit`: family/target, Enter/Return, arguments/result digest where approved, zero visits | Input 7; refresh Analyzer/generator | Observer; HB governance defines exposed API | 1,024 families proposed | Required callback unavailable, unbalanced/missing phase, or zero visit inferred from empty list/timing |
| `cache.reuse`: CachedNode/Table/Entry identity, lookup, hit/miss/source | Input 7; refresh Analyzer/generator | Observer; Core cross-check | Included in 1 MiB/event, 1,000,000-event caps | Required identity unavailable or reuse inferred from producer/timing without direct observation |
| `trace.control`: start/stop, adapter health, sequence, backpressure, loss, closure | Inputs 3 and 8; capture steps 2, 4–6; refresh Observer boundary, Loss/order, Closure/receipt | Observer + Host; Deployment validates signer/lease | 64 MiB trace, 64 KiB receipt proposed | Missing counters, late start, unclosed child, loss/gap, truncation, unsigned/stale receipt or post-close event |

## Ordered digest and loss mapping

PQ-09 requires preserving raw order, then hashing the ordered trace and binding exact length/digest to a signed receipt. PQ-10 proposes contiguous global ordinals and a canonical digest. The capture checklist does not define global ordinal assignment, cross-source merge/tie order, exact canonical bytes or recurrence; these remain owner decisions tracked in the reader recheck. Existing Core per-process witness digest and sequence do not establish this global order. Do not mark the digest gate passed from those legacy fields.

Loss/gap is represented by observer counters and explicit unavailable declarations, checked against source/process coverage and interval. A required unavailable class, missing counter, nonzero drop, unexplained gap, duplicate/reorder or truncation yields `EvidenceUnavailable`. An exclusion is `OutOfScope` only if approved before the attempt and bound to G1/profile. Zero reported drops without a complete source inventory does not establish completeness.

## Closure mapping and ambiguities

PQ-09 capture steps 4–6 require lease/process/attempt recheck, evaluator/compiler/child termination, ordered raw trace digest, length and signed same-attempt receipt. PQ-10 requires authenticated closure, zero loss/gap and receipt fields. The following still need owner decisions before a reader can verify closure:

- Which source owns the authoritative start/stop boundary and how observer startup is proven to precede both evaluator and Csc creation.
- How “all child processes terminated” is represented when process collection itself can lose a child event; what independent completeness proof closes that gap.
- Whether control events have a process key, explicit collector identity or a permitted null reference; current contract wording requires `processKey` per record but does not define control records.
- Exact receipt-to-G1 and same-attempt fields, signature canonical bytes, key freshness/revocation lookup time and post-close event handling.
- Whether ordered digest denotes chained record digests, raw framed stream digest or both; exact relationship and counts are unresolved.

Until resolved, closure receipt design is `Proposed`; a signed receipt cannot be treated as proof of exhaustive coverage by itself.

## Limits and result

PQ-10 draft bounds: 1,000,000 events; 64 MiB trace; 1 MiB/event; 8,192 process keys; 65,536 input reads and 65,536 generated outputs; 16,384 analyzer loads; 1,024 callback families; 256 MiB referenced artifacts; 64 KiB receipt. All require owner approval. Existing Core reader bounds are schema-specific and do not approve these global values.

Commands/outcomes: read-only `git rev-parse`, scoped `git status --short`, `Get-Content` of queue/checklist/contract/phase/handoffs and source cross-references; no build, test, restore, runtime, WinUI or project graph work. No live evidence was created.

Evidence links above cover only the reader-first design. Blockers: approved G1 tuple and independent pins, observer adapter/deployment/key/revocation, owner-approved global order/byte/closure contract, and one original-attempt signed receipt. Next pool: owners resolve the listed identity/order/closure ambiguities; Core then reviews a versioned reader against owner-provided fixtures before any capture. No G1 or G2 pass is claimed.
