# PQ-09/10 · receipt model decision comparison

**ID:** `PQ-09-10-RECEIPT-MODEL-DECISION-v1`  
**Owner:** HB governance + independent observer define G2 coverage/issuance; Core owns reader acceptance; Deployment/controller and Host own G1/attempt/process joins; observer key custodian owns observer key validation; Independent Verifier + schema owner decide verdict mapping.  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`. This comparison does not select a model or modify schema.

## Revision basis and exact inputs

Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c` with unrelated local source change preserved; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` per handoff. Concurrent Core local documents and HB source change are preserved.

Exact inputs: [G2 receipt proposal](PQ-09-10-g2-receipt-proposal.md), [receipt scenarios](PQ-09-10-receipt-scenarios.md), [verdict closure map](PQ-09-10-verdict-closure-map.md), [ordering decisions](PQ-09-10-ordering-decisions.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [PQ-17/20 verdict review](../archive/QualificationTrustPlan/PQ-17-20-verdict-review.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md), [Studio](../RepairPlan/handoff-studio.md), [Studio roadmap](../handoff-studio.md) handoffs. These are design references only.

## Model comparison

| Concern | Aggregate: one signed closure receipt | Split: per-class/per-interval receipts + one final closure receipt | Reader acceptance gate for either |
|---|---|---|---|
| Cardinality | Exactly one receipt for one G2 evidence item, one original attempt, one continuous interval. | Exact profile-defined number of receipts per required class/interval, plus exactly one final closure receipt. Final manifest lists every part exactly once. | Owner-defined IDs, counts, order, duplicate/reuse rules, and complete requirement-to-evidence mapping. Missing, extra, duplicate or unconsumed refs refuse or remain Incomplete/Blocked as appropriate. |
| Exact bytes | Signature covers canonical receipt bytes; receipt binds exact trace/manifest bytes by length and digest. | Each part has exact signed bytes; final signed receipt binds canonical ordered list of part IDs/digests and final trace/manifest bytes. | Resolve immutable bytes by digest; reject noncanonical/truncated bytes, digest disagreement or mutation. Digest fields do not substitute for signature or completeness. |
| Observer signature | One observer signature authenticates the aggregate closure statement. | Each required part and the final closure receipt need authenticated signer/role rules; final receipt must bind all part signatures/digests. | Observer signer, key ID, algorithm, custody and current revocation evidence are distinct from the top-level Independent Verifier verdict signer. Missing/stale/revoked key blocks positive G2; invalid/unauthorized signature is Refused. |
| Ordering/digest | Receipt binds one global ordinal stream, source checkpoints, raw length/SHA, final ordered digest/domain, event count/range and process inventory digest. | Each part binds its range/count and source; final receipt proves deterministic part order, no gap/overlap, and binds global count/range/digest. | Approved framing, merge point, ordinal and digest recurrence/profile; independent fixtures; recompute against exact resolved bytes. Any duplicate, reorder, gap, overflow or mismatch prevents G2. |
| Child-process closure | Single statement binds complete process registry and interval, all starts/exits/containment, health through exit and proof that loss could not hide a descendant. | Parts may carry per-process/interval details; final receipt must bind exhaustive registry and prove closure across all parts and boundaries. | Late observer start, untracked/live child, missing exit, ambiguous identity or collection loss that could hide a child means closure unconfirmed. Signature cannot cure missing observation. |
| Partial delivery | Missing/truncated aggregate means no closed G2 evidence item. | Any missing part or missing final receipt means the set is incomplete; verified subset never passes. | Preserve original bytes and exact reason. Do not retry with a different attempt to fill the missing object. |
| Replay and attempt binding | One receipt binds the unique original attempt, G1 tuple, challenge, invocation and compiler input. | Every part and final receipt bind identical attempt/scope; final receipt rejects cross-attempt parts and reused receipt IDs. | Duplicate/replayed receipt, stale source sequence or attempt mismatch is rejected/refused; no second-run repair. |

## Eight scenario comparison

| Scenario | Aggregate expected result | Split + final expected result | Minimum owner choice point |
|---|---|---|---|
| Missing interval | The one required interval is absent or not continuous: G2 `EvidenceUnavailable`, verdict `Incomplete`/`Blocked`. | Missing/overlapping/duplicated required interval: final closure cannot assert completeness; same result. | Exactly one interval or profile-defined multiple intervals; IDs, order, continuity and count. |
| Missing event class | Required class omitted or unavailable in aggregate: G2 `EvidenceUnavailable`, verdict `Incomplete`/`Blocked`. | Required class part absent or omitted from final manifest: same. | Required class list, pre-attempt exclusions, class-to-evidence mapping and per-class count. |
| Observer restart | Interval continuity is unproven unless approved profile explicitly allows resumable same-attempt capture; default remains unconfirmed. | Final closure must prove identity, source/ordinal continuity and no missing period across parts. | Restart terminality; observer/key identity continuity; sequence and epoch reset semantics. |
| Process-tree gap | Missing child identity/start/exit/containment or health prevents aggregate closure. | Parts cannot independently close; final receipt must prove complete registry across all intervals/classes. | Registry fields, collector identity, containment proof and treatment of lost child events. |
| Duplicate/reordered event | Global ordinal/count/digest check fails; malformed or conflicting identity is `Refused`, missing/ambiguous evidence is `EvidenceUnavailable`. | Same within or across parts; final closure must reject repeated, reordered or overlapping ranges. | Merge point, ordinal source/type, part ordering, source sequence and replay rules. |
| Digest mismatch | Raw or ordered digest/length/count mismatch blocks G2; tampered/noncanonical bytes are `Refused`. | A part mismatch or final digest not binding all exact parts blocks G2; no subset acceptance. | Digest domains/recurrence, canonical bytes, raw-vs-ordered relation and exact final-to-part binding. |
| Signer invalid/key revoked | No positive G2; absent current revocation input is `Blocked`/`Incomplete`, invalid signature/authority is `Refused`. | Any required part or final signer failure blocks complete set; invalid signer is `Refused`. | Signer cardinality, permitted key rotation, algorithm, custody source and revocation freshness. |
| Partial delivery | Missing/truncated aggregate: `EvidenceUnavailable`; malformed bytes: `Refused`. | Missing part/final: `EvidenceUnavailable`; unknown/duplicate part or invalid manifest relation: `Refused`. | Exact receipt count, completion signal, resolver semantics, duplicate policy and receipt reuse. |

Across both models, missing required evidence is not a verified failure. Keep G2 `Blocked`/`EvidenceUnavailable` and verdict `Incomplete`/`Blocked`. `Rejected` requires an authenticated verified failed check. `Refused` describes invalid, unauthorized, malformed or mismatched input. Do not collapse the states.

## What v1 can represent today

PQ-17/20 v1 can syntactically represent an opaque aggregate as one G2 evidence reference with `evidenceId`, `digest`, `receiptId`, `receiptDigest`, same-attempt/subject/policy/scope joins, `independentSource`, `limitsDigest`, and `rows[G2].evidenceIds`. It can also syntactically list several opaque evidence references for G2 because the row contains an evidence ID array. Thus either shape can be *pointed to* in v1.

Neither shape is semantically closed by v1 today. The schema does not type receipt profile, interval/class IDs, part order/cardinality, raw bytes and digest domains, ordinal/count/source loss, process tree/closure, unavailable/gap states, observer signer/key custody/revocation, or the relation between parts and a final closure receipt. Generic receipt bindings cover attempt, challenge, subject, policy, scope, pins, outcome and publication state, but do not encode all PQ-09/10 closure obligations. The top-level verdict signer is not an observer receipt signer. V1 therefore cannot admit either model as a complete G2 proof without an approved versioned external G2 receipt/coverage contract and explicit binding from the G2 evidence reference to that contract.

## Exact owner decisions still required

1. **Independent Verifier + schema owner:** choose aggregate, split, or explicitly versioned hybrid; define exact cardinality, class/interval IDs, ordering, requirement-to-evidence mapping, duplicate/reuse policy and evidence consumption rules.
2. **HB governance + independent observer:** define typed closure fields and signature coverage for exact bytes, observer identity, event inventory/order/digests, process registry, interval, loss/gaps and unavailable declarations.
3. **Deployment/controller + Host:** define G1 and original-attempt joins, observer start/stop and complete child-process proof.
4. **Observer key custodian/security:** define signer authorization, algorithm, custody reference, current revocation authority/freshness and any rotation semantics.
5. **Core:** review bounded reader joins and refusal outcomes against owner-provided independent fixtures after decisions are versioned.
6. **Publishing:** define immutable receipt/manifest/raw-trace resolution and failure behavior.

No numeric bound is chosen; PQ-10 caps remain `Proposed`. Until these decisions and external inputs exist, receipt acceptance is `Blocked`/`EvidenceUnavailable`; G1/G2 remain `NotRun`.

## Commands, evidence and next pool

Read-only review commands/outcomes: `git rev-parse HEAD`, scoped `git status --short`, and `Get-Content` of the exact inputs above. Only this new file is owned. No tests, restore, build, runtime, WinUI access or graph inspection. No trace, signature, fixture, approval, pin or verdict was created. Evidence links above are design references only.

**Next pool:** schema/Independent Verifier owners version the receipt model and cardinality; observer, Deployment/Host, security and Publishing resolve their field contracts; Core then performs a reader-only conformance review against independent fixtures before any live capture is considered.
