# PQ-13–16 · evidence-template review

**ID:** `PQ-13-16-TEMPLATE-REVIEW-v1`. **Owner:** Architecture, IP, EDA, Release, independent observer; Core/HB + Studio own exact attempt binding at their boundaries. **Status:** `Proposed` / `Blocked`; evidence `EvidenceUnavailable`; acceptance `NotRun`.

## Revisions and reviewed inputs

At review, Core HEAD was `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`, Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`. Core had concurrent local edits in docs/handoffs and Verification/Reopen sources; preserved. Fresh Studio handoff records Studio Integration/ToolProviders scoped work and no WinUI access. No shared file was edited.

Exact inputs: [QualificationTrustPlan queue](README.md), [PQ-13–16 evidence template](PQ-13-16-evidence-template.md), [physical evidence phase](05-physical.md), [PQ-17/20 scoped verdict schema](PQ-17-20-scoped-verdict-schema.md), latest visible [Core/HB handoff](../RepairPlan/handoff-core-hb.md) and [Studio handoff](../RepairPlan/handoff-studio.md). Read-only commands: `Get-Content`, `git rev-parse HEAD`, `git status --short --untracked-files=no`. No build, test, restore, runtime or WinUI/graph command was run.

## Audit findings

| Area | Template coverage | Review result / remaining input | Refusal if absent or inconsistent |
|---|---|---|---|
| Subject digest / intent (PQ-13) | Canonical subject digest; source snapshot/BIR/HWIR/implementation/mapping pins; selected root; protocol, widths, reset, latency/stall, state/memory and signed IP scope | Good reader fields. Still requires external canonical intent bytes, owner-issued implementation/root mapping, signed IP rights and a stable canonicalization rule across all six identities | `SubjectDigestMismatch`, `MappingAmbiguous`, `UnsignedOrOutOfScopeIntent` |
| Supplier package (PQ-14) | Release manifest, approval receipt, license/SBOM, component and collateral inventories, installed byte manifest and subject binding | Good package closure fields. Add per-artifact custodian/source, transfer/receipt time and authenticated recipient/custody reference; these do not currently form an explicit custody chain for every installed/collateral byte | `SupplierReferenceUntrusted`, `CustodyGap`, `InstalledBytesUnlisted` |
| Runtime lock / constraints (PQ-15) | Tool/PDK versions and bytes, image/path/flags, LEF/Liberty/SDC, constraints, corners/units, expiry/revocation and tuple pins | Good tuple fields. Runtime, constraints and supplier records need explicit same-attempt attestation/receipt references and loss/unavailable semantics from deployment/observer | `RuntimeTupleMismatch`, `ConstraintMissing`, `RuntimeEvidenceUnavailable` |
| Reports and observer (PQ-16) | Report stage/type/input/output/parser/units/corner/constraints, missing stages/withheld metrics, challenge/ordered trace/loss, signed observer receipt | Good same-attempt and completeness fields. The main envelope has `supplied_files`, but report, receipt and signature rows do not all reference a single immutable evidence ID + exact raw byte length/SHA + custody owner consistently | `EvidenceReferenceIncomplete`, `ReceiptBindingMismatch`, `ObserverGap` |
| Attempt binding | Top-level attempt/invocation/claim and PQ-16 challenge; all PQs require one subject/attempt | Needs exact subject/policy/scope tuple and one immutable cross-document binding record. Template allows `unavailable` for some invocation/claim values; physical acceptance must keep them unavailable/blocked, never treat them as wildcards | `SameAttemptMismatch`, `ScopeBindingMismatch` |
| Owner/custody | Owner and reviewer; supplier, IP, Release and observer ownership listed by section | Role fields are useful but identity, custody transfer, approved signer roots, timestamps and receipt authority are external and absent. Do not treat named role as trust approval | `UntrustedOwnerOrSigner`, `CustodyGap`, `EvidenceUnavailable` |
| Limits/refusal | Declared document/report/manifest bounds and refusal checklist | Numeric values are placeholders until owners approve exact values per artifact and aggregate; need pre-allocation enforcement and explicit aggregate/transport ownership. No inferred cap or verified receipt exists | `BoundExceeded`, `LimitUnapproved`, `EvidenceUnavailable` |

## Scope separation

The template's scope matrix must remain strict. `Standard` and `ExtendedLocal` evidence cannot promote a physical or independent qualification status. `Protected` and `Remote` require their own approved deployment/credential/containment inputs, distinct attempt and verdict. `Physical` PQ-13–16 evidence is only eligible input for PQ-17 review after same-attempt external verification. `COST1/COST2` stay separate paired measurement rows under their own workload/provider/receipt contract; physical reports cannot stand in for COST samples and COST cannot fill physical report gaps. No artifact or result is re-used across these scopes without a separately approved binding.

## Exact external inputs still missing

1. IP owner's canonical sequential intent, signed rights/expiry and root/mapping confirmation, each with raw bytes, length, digest and custody chain.
2. Supplier's signed release/approval bundle, complete component/license/SBOM/collateral manifest and Release owner's installed-byte attestation.
3. EDA/Release-approved runtime lock, actual tool/PDK/image and constraint bytes with independent pins, revocation/expiry source and same-attempt receipt.
4. Independent observer identity/trust root, approved challenge/configuration, raw stage reports, ordered trace, loss/gap record and signed receipt for the original attempt.
5. One canonical subject/policy/scope/attempt tuple and immutable evidence-reference inventory used by every package/report/receipt.
6. Named custodian and authenticated recipient for each transfer, approved size/count/aggregate limits and fail-closed refusal codes.

No supplier collateral, IP mapping, runtime lock, physical report, owner approval, pin or receipt was supplied or invented. This is a document audit only; it does not certify the underlying template as `ReaderReady` and does not create qualification evidence.

## Next pool

IP + Architecture provide the canonical intent and mapping bundle; supplier + Release provide signed package and installed-byte custody; EDA + Release provide the pinned runtime/constraints tuple; governance + independent observer provide trusted identity, same-attempt raw reports and closure receipt. Then align one evidence-ID/custody envelope and approved per-file/aggregate limits before a bounded reader review. Keep protected/remote, physical, and COST scopes independent throughout.

