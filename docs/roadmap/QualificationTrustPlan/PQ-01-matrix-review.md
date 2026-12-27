# PQ-01 matrix · independent reader review

**Review ID:** `PQ-01-MATRIX-REVIEW-2026-12-27-01`
**Status:** `Proposed` · findings only; no matrix or policy change
**Owner:** Core reader reviewer; governance owns disposition
**Core HEAD:** `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`
**HB HEAD:** `9b71dd854d34f220998249558c5d5509a8cdf93c` (as recorded in current Core/HB handoff)
**Studio HEAD:** `76ffca4459ac417b072cc06288601538a0dad062` (as recorded in current Studio handoff)

## Exact inputs

- [QualificationTrustPlan queue](README.md) at Core HEAD above.
- [PQ-01 matrix v3](PQ-01-threat-control-matrix.md), lines 1–43; reviewed as an untracked working-tree artifact.
- [PQ-01/authority threat draft](02-authority.md), including its explicit statement that controls are draft obligations, not approved policy.
- Current [Core/HB handoff](../RepairPlan/handoff-core-hb.md): latest scoped F14 entry records Core `64eca38…` and HB `9b71dd8…`, with conditional runtime/fault-injection still `NotRun`.
- Current [Studio handoff](../RepairPlan/handoff-studio.md): latest scoped F39 entries record Studio `76ffca4…`; authority and PQ evidence remain separate from the local Studio work described there.
- [CSharpHlsRunPolicyReaderV1](../../../src/CircuitWeave.Cli/CSharpHlsRunPolicyReaderV1.cs) and [CSharpHlsCompileService.Policy](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Policy.cs), read-only at Core HEAD.

The v2 matrix's older source revisions are correctly identified as stale context in v3, not current evidence. The handoff files themselves have uncommitted working-tree content; the cited repo HEADs pin source revisions but not those mutable handoff bytes.

## Row-by-row review

| Matrix row | Finding | Correction needed in matrix (review recommendation only) |
|---|---|---|
| 19 · Producer self-assertion | Accurate with a boundary caveat. The reader requires the local `independent-qualification` check in Qualification and refuses when required local checks are not passed. The source models supplied `PolicyEvidence`; it does not authenticate an independent signer or verify a PQ-17/20 verdict. The row already states this gap and says `CWHLS2010` is not signature verification. | No factual correction. Keep “independent verdict/evidence” clearly under proposed control/evidence, not as something enforced by this reader. |
| 20 · Request/snapshot/producer substitution | Accurate. `TryResolveBound` compares with expected request/snapshot/producer/profile arguments; the caller derives producer identity from its input options. The matrix correctly says local equality is not an independent pin anchor. | No factual correction. Evidence from a producer-supplied digest must not be described as independent expected-pin evidence. |
| 21 · Replay / run confusion | Accurate. Request-derived `RunId` plus session equality is not an authority-issued attempt/challenge or durable one-shot record. The row's control and gap are appropriately Proposed / explicit. | No factual correction. Keep “mismatched local tuple refuses” scoped to those local compared values. |
| 22 · Deployment/tool/runtime substitution | Gap is accurate, but “Qualification remains refused when required independent qualification evidence is not passed” can read as if the reader validates deployment/runtime evidence. It does not; it checks the required local `independent-qualification` outcome. | Qualify refusal as: “Local Qualification admission is refused if the required `independent-qualification` check is missing or not `Passed`; this does not validate the approved deployment/runtime tuple.” |
| 23 · Observer coverage/loss | **Confirmed overclaim.** The hard-coded required check list has no PQ-09/10, G2, observer coverage, or loss-accounting check. The matrix says “Missing required check remains `NotRun`, blocking local admission,” which can imply observer evidence itself is a reader-enforced requirement. | Qualify as: “Only a missing/non-passed check in the reader's actual required list blocks local admission. No explicit observer/G2 check is present here; observer coverage remains external evidence and is not validated by this reader.” |
| 24 · CA/endpoint revocation | **Confirmed overclaim.** The first and last cells correctly say there is no CA/revocation reader, but “strict qualification cannot pass without the required independent evidence” implies the reader proves CA revocation evidence. It does not; a local check outcome is not proof of revocation validation. | Replace with the same limited boundary: “No direct Core refusal maps to CA revocation. A non-passed required local `independent-qualification` check blocks local admission, but this reader does not establish revocation status.” |
| 25 · Downgrade/publication | Accurate for local behavior: refusal serializes null `effectiveMode` and `NotRun` publication/verification; promotion/mode mismatch checks exist. The row also limits its claim to local behavior. | No factual correction. Keep cross-component downgrade prevention as an open evidence obligation. |
| 26 · Secret leakage | Accurate and appropriately marked as plan-only / not established by this reader. | No factual correction. |
| 27 · Supplier/physical detachment | Gap is accurate, but “Qualification admission remains blocked when its required independent check is not passed” again risks implying that the named local check verifies supplier/physical evidence. | Qualify as: “A missing/non-passed local `independent-qualification` check blocks local admission. The reader does not validate supplier or physical evidence; their binding remains an external PQ-13–17 evidence obligation.” |

### Evidence for findings

- Reader requires exactly `compile-inputs`, `byte-identity`, `isolation`, `root-ownership`, `hwir-legality`, plus `engineering-session-lock` for Engineering/Qualification and `independent-qualification` only for Qualification; missing required checks are added as `NotRun`: [reader lines 113–138](../../../src/CircuitWeave.Cli/CSharpHlsRunPolicyReaderV1.cs).
- `PolicyEvidence` is a local `(Id, Reason, Outcome)` value and the reader's decision tests outcomes; this shape contains no receipt signer, CA revocation, observer trace, or supplier identity: [reader lines 75–93 and 113–138](../../../src/CircuitWeave.Cli/CSharpHlsRunPolicyReaderV1.cs).
- `TryResolveBound` delegates identity comparison to `MatchesRequest`, including caller-provided request/snapshot/producer/profile values: [reader lines 53–60 and 195–212](../../../src/CircuitWeave.Cli/CSharpHlsRunPolicyReaderV1.cs); caller constructs producer identity from its options at [policy caller lines 113–120](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Policy.cs).
- Caller refusal output sets status `Refused`, code `CWHLS2010`, null effective mode, and `NotRun` publication/verification: [policy caller lines 69–81 and 169–210](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Policy.cs).
- Queue explicitly says observer adapter/same-attempt trace and CA/mTLS credentials, independent pins, receipts, supplier/physical collateral, and verdict are absent: [queue lines 15–24](README.md).

## Revision and evidence-integrity review

The matrix source revisions match the latest Core/HB and Studio revision values found in the current handoffs. The previous v2 revisions are called stale in v3, so there is no confirmed stale-source substitution. One reproducibility limitation remains: both handoff documents have local uncommitted edits, while v3 identifies only repository HEADs and not handoff entry IDs or exact handoff file digests. The matrix already treats those handoffs as context rather than PQ-01 evidence. For a future frozen/sign-off revision, bind the exact handoff entry/revision (or bytes/length/SHA) so a reviewer can reproduce the “current” status snapshot.

## Scope and outcome

No matrix, shared document, schema, production source, or handoff was edited. This review does not promote the matrix or any evidence status and does not create authority or verdicts. Matrix v3 remains `Proposed`; its controls remain unapproved. Reader review is complete for the listed rows, with corrections needed for rows 22–24 and 27 as stated above.

Commands/outcomes: read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, `rg`, and handoff fragment reads. No tests, restore, build, smoke, or runtime commands. WinUI and its transitive graph were not inspected.

**Blocker / next pool:** matrix owner should apply or explicitly disposition the four wording corrections, then governance should review the control owners and evidence sources. PQ-02 role/pin decisions, PQ-03/04 deployment tuple, PQ-05/06/07/18 revocation inputs, PQ-09/10 observer evidence, PQ-13–16 supplier/physical inputs, and PQ-17/20 verifier joins remain externally blocked; this review supplies none of them.
