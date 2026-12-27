# PQ-07/08 · v3 closure crosswalk independent review

**ID:** PQ-07/08 v3 crosswalk review; **revision:** v1  
**Owner:** independent reader review; PQ-02 register + Authority/schema and Host/Studio decision owners  
**Status:** `Proposed` / `Blocked`; inputs `EvidenceUnavailable`; execution `NotRun`.

## Basis

Core HEAD observed `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`. The [crosswalk v1](PQ-07-08-v3-closure-crosswalk.md), [owner template v3](PQ-07-08-algorithm-allowlist-owner-decision-template.md), [template v3 review](PQ-07-08-allowlist-owner-template-v3-review.md), [PQ-02 response template](PQ-02-v1-mapping-response-template.md), [D1–D6 owner decisions](PQ-07-08-pin-owner-decisions.md), and [owner input sequence](PQ-07-08-owner-input-sequence.md) are document inputs. The crosswalk and template are untracked; HEAD does not identify their exact bytes. HB and Studio revisions in the crosswalk are inherited references, not verified here.

## Findings

| Scope | Review finding and correction for a reader |
|---|---|
| Selector | The introductory paragraph correctly limits the selector to allowlist mapping where applicable; it does not decide TLS or receipt. However, D2–D6 say “same selector” without repeating that limitation. Read these as a shared conditional allowlist dependency, not as six TLS/receipt selectors or as a new mandatory gate for every review. Owner must define applicability. |
| Branch and bytes | Existing-item branch requires one named item and exact normative clause/version, bytes/boundary/length/SHA, scope, authority/signature, custody and status. Extension choice alone does not approve an extension. PQ-02 response similarly requires exact referenced-object semantics and rejects generic fields as proof. Mapping and all bytes remain unprovided. |
| D1 and D2 | The crosswalk asks for source boundary and independent peer pin, but its D1 row omits the explicit owner-decision criterion that validation gates G3 application data. Both rows should also make the later observed leaf DER length/SHA and comparison result on the actual admitted connection explicit; D3 mentions observations but does not state their full content. Source review alone cannot establish that result. |
| D3 and D6 | Both correctly require a same-session/original-attempt join and refuse missing mapping. D6 says the receipt reference “joins” several facts; the owner decision explicitly says PQ-17/20 v1 does not define the side/session semantics. Treat that wording as **required join under a future accepted mapping**, not proof that the current receipt slot encodes it. Require exact clause and immutable object bytes, independent source and signer, or a separately versioned owner decision. |
| D4 | Separate pin records, independent source, custody/readback and deployment selection are present. Verify independent delivery/correlation and exact role/endpoint/generation binding, as the owner decision requires; a reference or observed leaf alone cannot establish this. |
| D5 | The row separates policy from current status and refuses stale or unverifiable data. It does not enumerate chain/endpoint identity criteria, recheck points, overlap, cutover and retirement from the owner decision. Those inputs remain unresolved and must be specified before accepting rotation policy; no threshold or overlap is implied. |
| Refusal | Common fail-closed language covers blank, conflicting and unverifiable inputs, with proposed row examples; the named codes are not observed or newly approved. Missing evidence remains `Blocked` / `EvidenceUnavailable`, unchecked behavior `NotRun`; no signed rejection or positive verdict follows. |

## Outcome and handoff

The crosswalk is useful as a proposed reader map but needs the row-level clarifications above before it is treated as a complete closure map. No choice, pin, approval, credential, receipt, ID or reader result was supplied. D1–D6 remain open. Next, the crosswalk owner can clarify selector applicability, D1/D2 validation evidence, D5 rotation details and D6 conditional mapping; actual closure requires owner-supplied artifacts and independent verifier review.

**Checks/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, and `Get-Content` of crosswalk, owner decisions and PQ-02 response; template v3, v3 review and sequence were inspected in the immediately preceding pool. Only this review was created. No tests, build, restore, runtime, WinUI or graph access. No live evidence or current production-source verification was performed.
