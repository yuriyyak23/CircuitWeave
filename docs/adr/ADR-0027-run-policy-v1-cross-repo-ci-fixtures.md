# ADR-0027 — RunPolicy v1 cross-repository fixture distribution and CI

**Status:** Proposed / Pending review by Core Contract, Core CI, HardwareBridge CI, and repository-secret custodian. No owner approval is recorded. No workflow, fixture, remote, credential, or pin change is authorized by this draft. **Date:** 2026-12-13.

## Context

Core and universal HardwareBridge carry separate local copies of the RunPolicy v1 compatibility fixtures. The current Core fixture root is `tests/CircuitWeave.RunPolicy.Smoke/Fixtures`; the HardwareBridge root is `Compilers/HybridCPU_Compiler/HardwareBridge/Tests/RunPolicyV1/Fixtures`. A fresh read-only comparison of the current dirty trees found all 24 corresponding fixture paths byte-identical and matched the prior receipt pins. The [local parity report](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/artifacts/csharp-hls/run-policy-v1-interoperability/20261213/u1-cross-repo-current-parity-r2.json) is 11,458 B / SHA-256 `558041c4456fe055bd5d3fdccb34ca7e08f989a3817c391c8851271eacaf88a5`; it records Core HEAD `69beef9e84fb66b7f0f4d3ea534215addc5bb8dc`, HardwareBridge HEAD `30a230584249baeb53481a320b131bedbc1901c3`, 24/24 exact pairs, 24/24 prior-pin matches and zero mismatches. This is local `DiagnosticOnly/NotAdmitted` evidence, not hosted CI.

The modified [HB workflow](../../../HybridCPU%20Compilers/.github/workflows/hb-run-policy-v1.yml) checks out only HybridCPU-Compilers, prints the local HB fixture hashes and runs the HB-local reader smoke. It does not check out Core, compare Core fixtures, or trigger when Core fixtures change. Its nested SDK `global.json` is currently untracked (105 B / SHA-256 `69d9658aa917dc1cdd909d0f192fdc3eb410c501c8ed1d28052db05e7ccd06e4`); the workflow is tracked but modified. Consequently hosted Actions is `NotRun` until these changes enter a reviewed changeset and an actual hosted run occurs.

ADR-0023 and ADR-0026 already propose versioned readers and byte-identical shared fixtures before writers/hosts; ADR-0026 specifically requires that fixtures be reachable from both supported test/checkouts. Neither selects an operational RunPolicy v1 distribution mechanism or defines a hosted Core↔HardwareBridge parity job. This ADR narrows that unresolved operational gap. It does not redefine either reader contract or generic fixture-ordering decision.

## Decision proposed

For RunPolicy v1, publish an immutable, versioned fixture bundle and manifest as the canonical compatibility corpus. A proposed identifier is `circuitweave.run-policy-fixtures/v1`; the bundle should enumerate every relative path, byte length and SHA-256, including positive P/E/Q vectors, refusal vectors, and size-boundary vectors, and bind its origin to the exact Core commit SHA. After validating the bundle on a trusted post-merge Core event, Core CI dispatches HardwareBridge CI with the exact bundle version, manifest SHA-256 and origin Core commit SHA. HardwareBridge CI independently compares all checked-in fixture copies against that bundle before running its local reader test. Core and HardwareBridge CI each record the bundle version/digest and both source revisions in their job result. Release identifiers and bytes are immutable; a changed fixture set requires a new reviewed version.

An alternative, if owners prefer not to publish a fixture bundle, is a Core→HardwareBridge workflow dispatch carrying the exact 40-hex Core commit SHA. HardwareBridge checks out that exact commit, verifies the same fixture paths against its local copy, and records the Core SHA. Floating branch names such as `main` are insufficient as the compatibility identity. The dispatch token must be least-privilege, restricted to the required repository/action, unavailable to untrusted fork PR code, and handled with non-persistent checkout credentials. The Core commit SHA and fixture digests must be validated before any reader run. This alternative requires an explicit secret-custodian review.

The preferred immutable bundle avoids a moving Core branch dependency. Selecting either distribution mechanism, defining its publication/version owner, and changing any repository workflow or pin remain subject to the review and rollout below; this proposal makes no such change by itself.

## Ownership and review requested

These are proposed responsibility areas, not named assignees or approvals:

- **Core Contract owner** defines the canonical bundle contents, versioning, manifest, path/byte/hash rules, and compatibility fixtures.
- **Core CI owner** validates and publishes an immutable bundle or emits an exact-SHA dispatch only after the matching Core fixture change is reviewed.
- **HardwareBridge CI owner** consumes the selected bundle/commit, compares all local copies, runs the existing HB reader-only smoke, and preserves explicit `NotRun`/failure status when distribution is unavailable.
- **Repository-secret custodian** reviews token scope, fork-PR behavior, event authenticity, credential lifetime, and auditability if the dispatch alternative is selected or bundle access needs credentials.

Core and HardwareBridge contract owners also review the paired refusal and compatibility vectors. The listed areas do not imply that individual owners have been identified or have accepted this proposal.

## Compatibility, failures, and required refusal behavior

This proposal is limited to fixture distribution and hosted compatibility verification. RunPolicy v1 schemas, requested/effective mode binding, refusal categories, strict legacy behavior including `CWHLS1017`, and each reader's existing local test behavior retain their current meanings. It grants no mode authority, writer/host integration, production admission, or status promotion.

The distribution/preflight step must fail closed on an unknown bundle version, missing or duplicate manifest entry, unlisted extra fixture, unsafe relative path, byte-length/SHA mismatch, unavailable or unauthenticated bundle, absent exact Core SHA for the dispatch alternative, source-revision mismatch, or failure to inspect the full expected fixture set. It must not fall back silently to whichever local copy is present, accept partial compatibility, or report a cross-repository pass when only the HB-local smoke ran. A mismatch blocks the compatibility job and creates no writer, request, mode decision, or publication.

The test set must preserve the existing identical positive vectors, P/E/Q requested/effective-mode cases, seven result and five session refusal vectors, and six size-boundary vectors. It must also exercise bundle/manifest unknown-version, missing/extra-path, wrong-hash, changed-byte, stale-Core-SHA and dispatch-origin refusal cases. Core and HardwareBridge must continue to run their own reader tests against the same bytes; fixture identity alone does not establish behavioral compatibility, so the paired job must report both reader results separately.

## Rollout ordering

1. Core Contract, Core CI, HardwareBridge CI, and the secret custodian (if applicable) review this ADR and choose a distribution mechanism; record owner dispositions without inferring approval from local receipts.
2. Freeze the complete RunPolicy v1 fixture inventory and manifest in the selected immutable version. Verify all 24 current pairs and each reader's positive/refusal tests against those exact bytes.
3. Update the Core and HardwareBridge workflows in separately reviewed changesets to publish/consume the exact bundle version and dispatch SHA, or to checkout and compare the exact Core SHA directly. Include the nested SDK `global.json` in the reviewed HardwareBridge change that references it; keep the exact SDK pin unchanged unless a separate process proves and approves a change.
4. Require a real hosted Core run and a real hosted HardwareBridge cross-repository run, both recording revisions, bundle/manifest digest, per-file hashes and test outcomes. Only then report the U1 hosted compatibility gate as passed for that exact version/revision pair.
5. Keep writer/host integration and admission behind their existing ADR and package gates; this CI ADR does not reorder or waive them.

## Rollback

If the bundle is unavailable, the dispatch is untrusted, or either reader/fixture comparison fails, disable only the new cross-repository job and return to the existing HB-local reader-only gate. Report cross-repository hosted conformance as `NotRun` (or `Blocked` when the required bundle/dispatch is present but unusable); do not relabel an HB-local pass as a cross-repository pass. Preserve the existing fixtures and immutable receipts. Do not remove strict legacy coverage, update pins automatically, downgrade modes, or change any admission state.

## Current disposition

The 24/24 local comparison is fresh for the pinned dirty HEAD pair but does not prove a repeatable shared distribution or hosted compatibility job. Hosted Actions remains `NotRun`; Core contract/CI, HardwareBridge CI and secret-custodian approvals remain `NotEstablished`. Keep the existing HB reader workflow local-only until the owners choose and approve the distribution contract and the exact hosted checks pass. No code, workflow, fixture, global.json, remote, or pin change is authorized here.
