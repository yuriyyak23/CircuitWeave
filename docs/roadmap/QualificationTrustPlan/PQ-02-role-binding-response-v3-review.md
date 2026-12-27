# PQ-02 role-binding response v3 · independent document review

**ID:** PQ-02-role-binding-response-v3-review-20261227-01
**Owner:** Deployment + Core + Studio; authority, verifier and governance owners resolve their respective open decisions.
**Status:** Proposed / Blocked; evidence unavailable; runtime NotRun.

Revision 3 improves the blank response form. It does not establish that any submitted evidence, authority, quorum or mapping exists. The following checks are of the documented form, not a live reader or an approval.

| Slot | Shape and coverage observed | Remaining issue and refusal |
|---|---|---|
| A · receipt signer | A single object, `decision: UNRESOLVED`, explicit signer path, canonical bytes, separate registry signed bytes, signature coverage and custody, plus receipt signed bytes and tuple reference. The indentation note now agrees with the snippet. | `grant_receipt_tuple_reference` and custody fields are empty references; the form does not define their resolver, exact custody-edge byte identity and signature verification rule. Missing or unresolvable links refuse receipt acceptance. |
| B · observation source | Single unresolved object includes source registry signed bytes, signature coverage, capture receipt signed bytes, raw observation identity and custody fields. | No explicit typed ordered custody edges tie capture point to receipt signer and reader, and raw observation has no explicit signature/capture-receipt coverage link. `grant_receipt_tuple_reference` alone cannot establish same-attempt binding. Refuse independence or join without the authenticated chain and exact bytes. |
| C · quorum domains | Two domain objects are structurally separate, both `status: UNRESOLVED`, with independent target/authority bytes, signatures and custody fields. No threshold or role is chosen. | The form does not define allowed resolved `status` values or how a valid signed governance decision authorizes each exact target and quorum; signer roles and counting are still blank. An unresolved, absent or conflicting domain refuses that domain; receipt signature cannot authorize governance. |
| D · overlap | Ten pair rows are explicitly `UNRESOLVED`; the pre-existing issuer/verifier separation remains mandatory. Governance evidence, authority, custody, version and refusal columns exist. | The decision is one token, but the same-principal/same-key cells have no defined value type or conflict rule with `PERMIT`/`DENY`; governance byte field does not explicitly request digest algorithm or independently checkable custody bytes. Missing or conflicting policy refuses dependent claims. |
| E · tuple mapping | One object per fixed item; `decision: UNRESOLVED`; separate source/target byte identities, signature references, custody, comparison rule and tuple paths. | Evidence IDs, signature references and custody refs remain placeholders with no typed evidence object or explicit link to slots A/B. The subject source is described in prose, not an exact PQ-02 path. Each item lists all tuple members without saying how inapplicable members are represented; no N/A may be inferred. Refuse unknown source/target path, byte identity, comparison or same-attempt join. |

## Selector and refusal boundary

The form makes revision 3 the sole response format and marks earlier prompts as context. Its `V1` / `EXTENSION` / `UNRESOLVED` selector is per role/tuple item. The separate [PQ-07/08 allowlist decision template](PQ-07-08-algorithm-allowlist-owner-decision-template.md) has one canonical selector for a different decision: exactly one existing named PQ-02 item with normative allowlist coverage, a formal versioned registry extension, or unresolved. Its legacy selector is non-authoritative. The two forms do not automatically select or override each other. Generic byte, role and custody fields in PQ-02 are not proof of allowlist coverage; an owner must supply the exact normative clause and matching artifact. Blank, multiple, partial or conflicting selector inputs remain blocked.

The snippets are visually consistent YAML mappings and the domain list has two separately nested objects; this is a document inspection, not a parser run. Examples carry empty evidence values and explicit unresolved statuses, not authority. The form calls missing/conflicting inputs fail-closed. Slot C's unresolved-to-resolved transition and Slot D's boolean vocabulary remain owner decisions; there is no basis to accept a filled response without validating those semantics and each exact reference.

## Owner inputs and blockers

1. Authority/registry owner supplies signed issuer and signer authorization bytes, byte identity, authorized scope, validity/revocation and independently verifiable custody.
2. PQ-17/20 schema/verifier owners specify exact receipt signer path, byte coverage and custody resolver; observation owners specify capture and transfer edges and receipt-to-observation binding.
3. Governance owners define separate quorum status transitions, counting/recusal, overlap values and their signed exact-byte decision with independent custody.
4. Deployment, Host and Studio supply matching original-attempt grant, ExpectedContext/admission, source and receipt evidence, tuple field paths and durable Consume/ACK evidence. Independent expected-pin custody remains required.
5. PQ-02 register and PQ-07/08 authority owners resolve the allowlist canonical selector with one exact clause or approved versioned extension and corresponding artifact evidence.

Until these inputs are supplied and verified, remain Proposed / Blocked / EvidenceUnavailable; no ReaderReady or qualification verdict follows. Next pool: a scoped owner-form correction for the specific shape/link gaps, then reader review of the returned frozen owner package and PQ-07/08 selector.

## Scope and evidence

- **Core revision:** `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; local changes present and preserved. HEAD does not freeze untracked or modified document bytes.
- **HB revision:** `9b71dd854d34f220998249558c5d5509a8cdf93c`; **Studio revision:** `76ffca4459ac417b072cc06288601538a0dad062`, as recorded in handoff/form context, not independently rechecked in their repositories in this pool.
- **Exact inputs:** [queue](README.md), [owner response v3](PQ-02-role-binding-owner-response.md), [response v2 review](PQ-02-role-binding-response-v2-review.md), [PQ-07/08 reader contract](PQ-07-08-reader-contract.md), [context crosswalk](PQ-07-08-context-crosswalk.md), [owner input form](PQ-07-08-owner-input-form.md), [allowlist selector](PQ-07-08-algorithm-allowlist-owner-decision-template.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md).
- **Limits:** Document review only; no owner responses, evidence IDs, credentials, pins, authority, signatures, receipts, approvals or verdicts created. No WinUI project or transitive graph inspected.
- **Commands/outcome:** `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` and `rg` used read-only. Initial PowerShell `rg` wildcard attempts returned a filename syntax error; corrected with `rg -g` and found the selector. Scoped `git diff --no-index --check` performed on this new untracked file. Tests, build, restore and runtime NotRun.
