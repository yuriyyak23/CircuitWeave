# PQ-COST · next-pool reader readiness review

**ID:** `PQ-COST-NEXT-POOL-REVIEW-v1`. **Owner:** Core/HB + Deployment; Studio supplies origin correlation path; independent measurement owner reviews evidence. **Status:** `Proposed` / `Blocked`; evidence `EvidenceUnavailable`; COST1 `NotRun`; COST2 `NotRun`.

## Revisions and exact inputs

At review, Core HEAD was `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`, Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`. Core had concurrent local edits, including docs/handoffs and Verification files; these were preserved. HB tree was reported clean by fresh HB handoff. Studio handoff records Studio Integration/ToolProviders scoped work; no WinUI was inspected or entered into a build graph.

Inputs reviewed: current [QualificationTrustPlan queue](README.md), [RepairPlan COST1/COST2 contract](../RepairPlan/09-cost.md), [PQ-COST intake](PQ-COST-intake.md), [correlation handoff proposal](PQ-COST-correlation-handoff.md), latest visible Core/HB and Studio handoff tails, Studio `src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsBridgeWorkspace.cs`, Studio `tools/LiveLocalPublicationCaller/Program.cs`, HB `Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/LocalMsBuildCompiler.cs`, Core `src/CircuitWeave.Cli/CSharpHlsLocalRequestFactory.cs`, and HB `CSharpCapture/CscCaptureHost.cs` for `cscJobUsage` fields/scope. Commands were read-only `git rev-parse`, `git status`, `Get-Content`, and `rg`; no build, test, restore, measurement or runtime command was run.

## Reader readiness audit

| Area | Reader-checkable expectation | Source state / exact missing input | Refusal |
|---|---|---|---|
| Paired identity | Immutable cohort plan binds one baseline sample and one follow-up sample; each retains side, pair, ordinal, fresh attempt/invocation and original Origin UUID | Studio measured CAS path creates a fresh `StudioBridgeCommitOrigin.CorrelationId` per `LeaseObservedProjectAsync`; no cohort/pair/side/ordinal fields there. Core/HB sink does not receive durable paired mapping. Need approved plan and side/sample map | `PairBindingMismatch` or `SameAttemptMismatch`; do not join by PID or order |
| Workload | Both sides pin exact request/project/snapshot/input bytes, command, source revision/diff, policy and expected functional output; follow-up declares one change | RepairPlan requires same inputs/runtime/policy with one COST2 cause changed; no approved pinned workload/cohort supplied | `WorkloadPinMismatch` / `Incomplete`; no cross-attempt substitution |
| Machine/cache | Record machine/OS/hardware, power/concurrency, storage, cache preparation/state and verification per planned run | No approved machine/cache protocol or external records supplied | `EnvironmentNotComparable`; separate cohort or refuse comparison |
| Warmup/repeats | Owner freezes order, warmups, measured count, intervals, missing-sample rule, outlier and summary method before collection | RepairPlan says agree counts and dispersion before COST1; no values approved. Intake draft bounds are not approval | `PlanNotFrozen` / `Incomplete`; never invent or impute samples |
| Raw counters | Preserve raw wall ticks/frequency, lock/read/commit ticks and boundaries, counts/bytes, outcomes and explicit availability; do not double-count nested intervals | Studio `StudioBridgeProjectPinMeasurement` holds CAS UUID/frequency/lock/read/commit counters only. `cscJobUsage` is `hardwarebridge/csc-job-usage/v1`, `cscJobObjectTree`, not whole Host. Host/whole-attempt provider and raw sink absent | `MeasurementUnavailable`, `InvalidFrequency`, `CounterScopeMismatch`; missing is not zero |
| Sink receipt | Exact record bytes/length/SHA acknowledged by authenticated approved recipient within original owner/lease deadline | HB caller drains child stdout to `Stream.Null`; Studio latest in-process measurement has no durable receipt. Need recipient, trust pins, receipt schema, acknowledgement, lifetime and retention | `SinkReceiptMissing` / `SinkUnavailable`; preserve CAS result |
| Recovery | Immutable sample and read-only reconciliation of original `CommitUnknown`; append linked resolution only | No approved sink recovery/receipt contract or same-attempt deployed record | `CommitUnknown` remains `Blocked`; no second CAS or replacement sample |

## Layered limits

The Core reader's existing **4 MiB** pinned execution JSON bound applies to that input document. Draft sink output limits remain explicitly **Proposed and unapproved**: **64 KiB** per record, **16 MiB** per cohort, **200 measured samples per side + 40 warmups per side**, and **256-byte identifiers**. No value is an accepted implementation cap, workload size, run count or performance threshold. Core reader owns the existing input check; Core/HB own proposed envelope parsing/serialization and pre-allocation checks; Deployment plus recipient/storage owner must approve transport/aggregate capacity; Studio/HB own bridge handoff size/lifetime. Approval must state exact values, scope, version and overflow refusal.

## Separate outcomes and refusal matrix

| Condition | COST1 baseline | COST2 follow-up / pair |
|---|---|---|
| Missing plan, workload pin, machine/cache record, required sample, sink receipt or counter scope | `Blocked` / `EvidenceUnavailable`; preserve missing field | Independently `Blocked` / `EvidenceUnavailable`; cannot borrow COST1 data |
| Invalid/absent origin or attempt tuple | `SameAttemptMismatch` / `OriginCorrelationMismatch`; COST1 not accepted | Same refusals plus `PairBindingMismatch` when pair points to wrong/missing baseline |
| Changed common inputs/runtime/policy/machine/cache or undeclared second change | Baseline is not comparable/plan incomplete | `WorkloadPinMismatch` / `EnvironmentNotComparable`; no COST2 acceptance |
| Bound overflow, malformed ticks/frequency or unknown scope | Refuse that input/record before allocation/write; `BoundExceeded` / `InvalidFrequency` / `CounterScopeMismatch` | Apply identical approved layers; no truncation and no relaxed pair aggregate |
| Sink timeout or missing exact-digest acknowledgement | `SinkUnavailable`; preserve already determined CAS outcome | `SinkUnavailable`; follow-up remains incomplete and pair unclosed |
| Original `CommitUnknown` not resolved read-only | COST1 unresolved `Blocked` | COST2 unresolved `Blocked`; do not issue second CAS or rerun to fill |
| Complete baseline only | Separate COST1 decision may be considered after approved evidence review | COST2 remains `NotRun`/`Incomplete` pending its own follow-up and valid relation |
| Complete pair with independent receipts | COST1 gets its own baseline outcome | COST2 gets its own comparability/change outcome; neither implies the other |

Codes above are proposed for intake review, not approved policy or observed results. Existing contract owners must approve exact codes before implementation.

## Missing external input register

1. Deployment-approved immutable workload/cohort plan, baseline/follow-up side map and exactly one declared follow-up change.
2. Independently pinned request/input/project/snapshot, source revisions, applied policy, binary/runtime/deployment tuple and expected output checks.
3. Approved machine/cache protocol with per-run state and verification.
4. Predeclared warmup/repeat/order/interval/outlier/dispersion plan and actual run budget within owner-approved limits.
5. Approved UUID issuer/authority and mapping from each fresh Studio Origin UUID to its own attempt/invocation and side sample.
6. Agreed bounded sink envelope, authenticated recipient/storage owner, trust pins, acknowledgement, retention and lifetime contract.
7. Raw counter provider with explicitly approved scope; Host-wide/process-tree provider if claiming whole-attempt counters. Existing Csc Job Object usage does not satisfy this.
8. Exact approved input/output limits and refusal codes, independently sourced signed receipts, and immutable raw records.
9. Original-attempt recovery contract for partial delivery and `CommitUnknown` without retry or cross-attempt repair.

## Evidence and next pool

The source-path facts above are static code evidence only. They do not prove a live paired sink, measurement, receipt, runtime counter correctness or independent acceptance. Numeric limits remain `Proposed`; COST1 and COST2 remain separate and both `NotRun`. Immediate next owner input: Deployment supplies the pinned cohort plan, workload and machine/cache protocol; Studio/HB agree an authenticated bounded sink that carries Origin/attempt identity and exact-digest acknowledgement; Core/HB names the reader/provider boundaries and approved per-layer bounds. Then the independent measurement owner can review the reader contract before any authorized capture.

