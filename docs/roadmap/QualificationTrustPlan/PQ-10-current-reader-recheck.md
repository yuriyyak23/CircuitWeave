# PQ-10 · current reader recheck after modernization

**ID:** `PQ-10-CURRENT-READER-RECHECK-66026e17-v1`  
**Owner:** HB observer governance + Core reader; Host/Deployment own original attempt, lease and pins.  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`.

## Revisions and exact inputs

Core HEAD `66026e17ac1e0ed0f491feb54207eff62711ebeb`; HB HEAD `c603dabee94d6968bdd13f5d2a788d882c6e8bcf`; Studio HEAD `6ceb6e049b3174a174a54e1d95e06f241b94bcb7`. Core and handoff documents have local changes; preserved. WinUI and its graph were not read.

Inputs: [QualificationTrustPlan queue](../QualificationTrustPlan/README.md), [phase 03 deployment/capture](../QualificationTrustPlan/03-deployment-capture.md), [RepairPlan CURRENT](../RepairPlan/CURRENT.md), fresh [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md), `src/CircuitWeave.Cli/CSharpHlsExactCaptureBindingV1.CompilerWitness.cs`, and `src/CircuitWeave.Cli/CSharpHlsExactCaptureBindingV1.KernelTrace.cs`.

## Source correspondences

`CompilerWitnessReader` uses bounded JSON options, rejects duplicate/unknown fields, checks action budgets, balanced Enter/Return or cache states, duplicate output slots, missing generator actions, per-process sequence/lifetime and complete per-node event streams. It verifies witness signatures and SHA-256 payloads, and binds launch metadata to a child process key.

`KernelTrace` checks runtime/files schema versions, zero reported dropped events, matching headers, attempt ID, issued/reservation pins, interval bounds, process count bounds, process parent/lifetime chains, loaded images, probes, file-read coverage and compiler companion access. These are concrete reader checks at the current Core revision.

## PQ-10 gaps that remain external

These readers are per-process/per-source checks. They do not establish a versioned global observer profile, canonical global ordinal merge, typed unavailable-event taxonomy, observer deployment/key custody and revocation, independently authorized G1 tuple/pins, or a signed same-attempt closure receipt containing global ordered digest, complete source inventory and loss/closure proof. Reported zero dropped events is a source condition, not independent exhaustive observer coverage.

The current modernization changed Core/HB/Studio revisions, so older PQ assumptions cannot be promoted automatically. The recorded Actual8080 attempt path, approved compiler/SDK tuple, observer adapter/config, original lease and independently held pins remain unavailable in the fresh handoffs. No reader-ready or G2 claim follows from source checks or RepairPlan build history.

## Limits and outcome

Read-only commands: `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, and `rg` over the two permitted Core reader files. No tests, build, restore or runtime; WinUI/graph excluded. No trace, adapter, receipt, pin, authority or verdict created. Evidence links above are source/design references only.

**Blockers:** approved G1 tuple and independent pins; observer adapter/deployment; profile and global digest contract; key custody/revocation; original same-attempt trace and signed closure receipt. **Next pool:** HB/Host supplies the external tuple and observer inputs; Core then maps current per-source checks to the approved global reader contract.
