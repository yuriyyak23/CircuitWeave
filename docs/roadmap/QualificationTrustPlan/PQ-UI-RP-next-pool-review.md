# PQ-UI-RP next-pool review · 2026-12-27

- **ID:** `PQ-UI-RP-next-pool-review-20261227-01`
- **Owner:** Studio Integration/UIv2 readiness reviewer; supplying owners remain Deployment/CA, Host/HB, Core and independent observer/verifier.
- **Status:** static document review `Proposed`; projection contract `ReaderReady (static)` as documented; all live protected readiness/capability `Blocked (live) / EvidenceUnavailable`; implementation/build/tests/restore/runtime `NotRun`.
- **Scope:** requested/applied policy, readiness, missing evidence, `CandidateOnly`, approved pin/provider dependency and capability-off projection. Document review only; no production UI/code, writer or capability activation.
- **Revisions observed:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core working tree has parallel tracked and untracked changes, preserved. Scoped Studio Integration/ToolProviders and HB `src` status were clean at observation. HEADs do not freeze working-tree bytes.

## Exact inputs

- Current [QualificationTrustPlan queue](README.md), read first; UI-RP is owned by Studio Integration/UIv2, depends on PQ-07/08 schema/pins, and must not enable capability without a provider.
- [UI-RP readiness matrix](PQ-UI-RP-readiness-matrix.md), including projection rules, UI-RP-01…24, state transitions, precedence and capability-off refusal.
- [UI-RP external input register](PQ-UI-RP-external-input-register.md), including owner, artifact, freshness/binding and refusal behavior for PQ-02, PQ-07/08 and PQ-17/20 inputs.
- Current [Core/HB handoff](../RepairPlan/handoff-core-hb.md) and [Studio handoff](../RepairPlan/handoff-studio.md), with latest relevant entries read at the observed revisions.

Commands were read-only `git rev-parse HEAD`, `git status --short`, `Get-Content` for the queue/matrix/register/handoff tails, and scoped `rg` against handoffs. No build, test, restore, runtime qualification or WinUI operation was performed. No WinUI files or transitive graph were inspected.

## Projection consistency findings

| Concern | Static finding | Reader/projection boundary |
|---|---|---|
| Requested policy | Matrix treats requested profile/mode as user intent, never evidence; UI-RP-02 and UI-RP-04 preserve an explicit Strict request and refusal. | Do not silently downgrade an explicit request to Standard/ExtendedLocal or infer an applied mode from request text. |
| Applied policy | Applied mode/profile is shown only from a same-attempt typed receipt matched to invocation, attempt, correlation, request, snapshot and policy pins. | `Applied` is a receipt projection, not approval/readiness/capability. Missing/mismatched context is blocked/refused, not reconstructed from candidate output. |
| Readiness | `ReaderReady (static)` means the schema/refusal mapping is known; `Ready (observed)` needs a current scope-matching provider observation; `Blocked (live)` records missing provider/credential/pin/lease/authority. | Static readiness cannot imply that a provider exists, was contacted, or is approved. A live observed state still leaves capability Off until its provider is approved for the requested mode. |
| Missing evidence | Matrix and register preserve typed missing/expired/revoked/incompatible/unverified conditions with owner and bounded reference; security/schema refusal precedes freshness, custody and completeness. | Do not collapse `EvidenceUnavailable`, `Incomplete`, `Refused`, `NotRun`, expiry or revocation into Passed. Keep bounded missing-evidence details even when a higher-precedence refusal is displayed. |
| CandidateOnly | Candidate metadata and local engineering results remain inspectable and are explicitly distinct from independent verdict/evidence. | CandidateOnly cannot fill an applied field or independently qualified row and never transitions directly to Passed/capability-on. |
| Pins/provider dependency | Register requires independently sourced ordered expected pins and actual provider artifacts. It explicitly notes current receiver client-leaf check versus missing deployment-supplied independent server-leaf pin. | Producer- or handshake-derived pins, local hashes and passive equality cannot supply independent expectations. Missing provider, credential, CA or either required pin keeps capability Off. |
| Terminal and recovery | Matrix/register keep Refused, Expired, Revoked, Cancelled and CommitUnknown terminal for the original tuple and require new approved attempt/challenge for recovery. | Refreshing readiness or wall-clock state cannot resurrect a terminal tuple or retry Consume/CAS. Preserve history and old bytes. |

No concrete contradiction was found between the matrix and register for this requested scope. They consistently separate requested and applied policy, static and live readiness, CandidateOnly and independent evidence, and capability-off refusal. The matrix’s `Applied → verdict reader` path remains conditional on its full same-attempt receipt/context and evidence checks; it is not itself a capability transition.

## Current external blockers

- **Deployment/CA:** approved deployment/controller and CA material, credentials/references, independent client/server DER pin pair, rotation and revocation policy.
- **Host/HB:** approved provider/runtime/supervisor and lease/session, fresh challenge, exact independent same-attempt `ExpectedContext`, one-consume result and durable lifecycle/ACK evidence.
- **Independent observer/verifier/publisher:** same-attempt signed receipts and immutable evidence for required scope/rows, trusted signer and current verdict lifecycle.
- **Studio Integration/UIv2:** consume the agreed bounded contracts reader-first and project their typed state; this review supplies no provider and changes no UI implementation.

These are absent/unapproved external inputs, not evidence that a provider or capability is ready. `ReaderReady (static)` remains document-level only; live state is `Blocked (live) / EvidenceUnavailable`; `NotRun` remains the runtime outcome.

## Next pool

1. Deployment/CA supplies versioned approved PQ-02/PQ-07 artifacts and independent client/server DER pins with revocation/rotation semantics.
2. Host/HB supplies the provider/lease/supervisor contract and independently bound same-attempt ExpectedContext/challenge/one-consume receipt.
3. Independent observer/verifier/publisher supplies the agreed PQ-17/20 signed evidence/receipt contract and lifecycle trust inputs.
4. Studio Integration/UIv2 maps those exact versioned inputs to requested/applied/readiness/missing-evidence axes, preserving CandidateOnly and terminal history, then performs reader-only integration review. Any later capability change requires the provider and complete approved gates; this pool does not authorize it.

Evidence links: [queue](README.md), [readiness matrix](PQ-UI-RP-readiness-matrix.md), [external input register](PQ-UI-RP-external-input-register.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md). No credentials, approvals, pins, provenance, provider observations or verdicts were generated.
