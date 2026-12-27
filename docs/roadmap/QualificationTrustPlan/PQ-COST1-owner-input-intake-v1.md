# COST1 owner input intake v1 · Proposed

**ID:** `PQ-COST1-owner-input-intake-v1-20261227-01`  
**Owner:** Core/HB + Deployment; Publishing, trust governance, independent verifier and Studio Integration/UIv2 supply their respective inputs.  
**Status:** `Proposed / Blocked`; D1–D7 unresolved; capture, COST1 and COST2 `NotRun`.

**Observed revision:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`. Studio `76ffca4459ac417b072cc06288601538a0dad062` and HybridCPU Compilers `9b71dd854d34f220998249558c5d5509a8cdf93c` are revisions reported by the reviewed handoffs; they were not independently checked in this pass. Core target crosswalk is untracked; existing local changes preserved.

**Inputs:** [queue](README.md), [capture crosswalk](PQ-COST1-capture-evidence-crosswalk.md), [D7 behavior matrix](PQ-COST1-consumer-scope-behavior-matrix.md), [D1–D7 template](PQ-COST1-owner-decision-template.md), [non-projection contract](PQ-COST1-nonprojection-contract.md), fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails.

**Limits and command outcome:** documentation only. `Get-Content` read the named documents, `git rev-parse HEAD` returned the Core revision above, and scoped `git status --short` identified the untracked crosswalk. No tests, build, restore, runtime, capture, reader or cache operation ran. WinUI and its graph were not accessed. No authority, identities, pins, credentials, approvals, provenance, receipts or verdicts are supplied.

## Blank owner intake

Every cell below is intentionally empty. The column headings define the exact response shape; they do not supply values or approve a policy. Record owner and accountable approver in the authority cell. References must resolve to owner-supplied artifacts; never place private keys or credentials here.

| Decision / required value schema | Value | Source / version | Signed-byte identity | Signer authority | Custody | Expected fixture | Refusal condition | Status |
|---|---|---|---|---|---|---|---|---|
| **D1 cache key:** ordered field list; canonical encoding and version; digest domain/algorithm; status inclusion; distinct attempt/scope/type behavior |  |  |  |  |  |  |  |  |
| **D2 freshness:** trusted-time source/version; max age and unit; uncertainty/equality boundary; recheck and reuse points |  |  |  |  |  |  |  |  |
| **D3 revocation:** authenticated source/version/epoch; ordering; supersession; outage/fork response; invalidation event |  |  |  |  |  |  |  |  |
| **D4 status:** standalone enum; `NotRun` boundary; terminal transitions and precedence; historical/current projection |  |  |  |  |  |  |  |  |
| **D5 cardinality:** versioned requirement IDs; min/max and sample ordinals; aggregate/member order; receipt reuse; raw bounds |  |  |  |  |  |  |  |  |
| **D6 roles:** publisher/verifier/signer role, identity and key references; permitted combinations, algorithm/framing and revocation |  |  |  |  |  |  |  |  |
| **D7 consumer:** media type/version/profile → typed result → attempt/subject/policy/scope → displayed provider, units, method, validity and limitations → allowed labels, prohibited PQ mappings, refusal and recheck/invalidation |  |  |  |  |  |  |  |  |

For each populated cell, owner response must specify:

- **Source/version:** artifact ID or resolver/path, schema/version, revision and effective interval.
- **Signed-byte identity:** original byte length and digest, exact signed projection/framing and receipt/member-set references where applicable; no digest is supplied here.
- **Signer authority:** owner/approver role, signer/key reference, scope, validity and revocation source, with the authorizing artifact reference.
- **Custody:** source, acquisition time and trusted-time source, immutable location/resolver, access/retention and transform history with separate digests.
- **Expected fixture:** owner-supplied fixture ID/version/digest, exact original attempt/scope binding, expected outcome and evidence source. A fixture is not an executed case.
- **Refusal condition:** exact missing/unavailable, mismatch/replay, expiry/revocation and cache/display consequence under the approved status policy.
- **Status:** explicit owner-provided decision status and approval reference. Blank remains unresolved; it does not mean approved.

## Cross-field admission and blockers

D1 must bind D5 membership and D6 role identities; D2/D3 must define freshness and revocation before reuse; D4 must define status precedence; D7 must retain exact type, original attempt, scope and limitations through display and prohibit coercion into PQ `Passed`, COST2, pair or G1–G5. Missing owner inputs remain `Blocked` or `EvidenceUnavailable`; capture, COST1 and COST2 remain `NotRun`. No row in this form is an assessment or verdict.

Next pool: Core/HB and Deployment provide versioned plan, context, pins and D1/D5 inputs; Publishing and trust governance provide receipt, custody, role, time and revocation inputs; independent verifier resolves D4; Studio Integration/UIv2 supplies D7 scope/display evidence. Review the supplied artifacts and their bindings before any separately authorized capture. [Capture checklist](PQ-COST1-consumer-scope-capture-checklist.md) and [crosswalk](PQ-COST1-capture-evidence-crosswalk.md) contain planned cases, not execution evidence.
