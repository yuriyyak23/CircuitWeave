# PQ-18 · ReadLivePins source mapping

- **ID:** `PQ18-READLIVEPINS-SOURCE-MAPPING-20261228-01`
- **Owner:** Architecture/IP/EDA; Core publication owner supplies caller contract, Host/CA owns authority provider.
- **Status:** `Proposed` / `Blocked`; runtime `NotRun`.
- **Revisions:** Core HEAD `66026e17ac1e0ed0f491feb54207eff62711ebeb`; current HB/Studio revisions are taken only from fresh handoff tails and are not used to claim this Core call chain.

## Exact inputs and limits

Read current [queue](README.md), [PQ-18 phase](02-authority.md#pq-18-ротация-и-отзыв), fresh Core/HB and Studio handoff tails, [CSharpHlsAppliedRunV1.cs](../../src/CircuitWeave.Cli/CSharpHlsAppliedRunV1.cs), and [CSharpHlsCompilationResult.cs](../../src/CircuitWeave.Cli/CSharpHlsCompilationResult.cs). WinUI and its graph were not inspected. Tests, build, restore and runtime were not run.

## Proven caller chain

1. `CSharpHlsAppliedRunV1.IInvocationLease` declares `ReadLivePins(Proposal, CancellationToken)` returning nullable `ClaimPins`.
2. `ParentInvocationLease` accepts a constructor callback `Func<Proposal, CancellationToken, ClaimPins?> readAuthority`; the callback body and its provenance are not defined in this file.
3. `ReadLivePins` checks cancellation, disposal, invocation equality, non-empty attempt, manifest hash shape and stable proposal identity. It serializes reads with `readGate`, calls `readAuthority`, then rejects null or changed pins under `stateGate`.
4. `CSharpHlsCompilationResult.PublishAsync` supplies three caller boundaries: before `authorizeClaim`/claim move, after `recover(attempt, ct)`, and after `PublicationOutcome.Committed` before handing off `AppliedRunPins`.
5. A post-commit read failure is caught after commit; the code preserves committed publication and withholds `AppliedRunPins`. This is a local post-commit containment behavior, not proof of revocation or external authority.

## Contract versus established caller

**Established:** the callback is intended to obtain facts independently of producer `PreparedEvidence`; proposal identity and returned `ClaimPins` are compared across calls; cancellation and disposal can refuse; the caller rechecks around claim/recovery/commit.

**Not established by these files:** who implements `readAuthority`; whether it reads a signed governance assignment, CA revocation, lease state or independent pins; its exact bytes, scope, epoch/version, freshness, signer trust, same-attempt correlation or durable receipt; whether callback reads are atomic with admission or commit. A local `ClaimPins` equality check cannot establish any of these external properties.

## Reader-first boundaries and refusal

- Null callback result, cancellation, disposal, proposal mismatch or changed returned pins yields refusal at the local caller boundary.
- If the callback returns stable local values without independently verified authority, the caller may pass its local equality checks while PQ-18 remains `Blocked`/`EvidenceUnavailable`.
- After commit, callback failure cannot undo publication; the current local behavior withholds the handoff pins. A separate lifecycle policy must define whether this is `Unknown`, `EvidenceUnavailable` or another approved result.
- No call site in the inspected scope proves assignment lifecycle/revocation precedence, generation rotation, lease/session closure or signed receipt continuity.

## Required external handoff

Host/CA must name the `readAuthority` provider and return an exact versioned contract: source bytes/reference, role/scope, invocation/attempt/claim binding, generation, epoch/version, freshness/revocation state, signer trust and read-to-admission/commit race semantics. Core publication owner must state the intended mapping of callback refusal to publication outcome. Independent verifier must resolve the provider evidence and receipt; no local callback result is a PQ verdict.

## Commands, evidence and next pool

- **Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, and `rg`; no build, tests, restore or runtime. No production or shared contract files changed.
- **Evidence links:** two Core source files, queue, PQ-18 phase and fresh handoff references above. No authority provider, credentials, pins, signed receipt or runtime observation supplied.
- **Limits:** Core caller only; no claim about uninspected callers/infrastructure. RepairPlan handoff outcomes remain separate from PQ status.
- **Status:** source mapping `Proposed`; provider contract `Blocked`/`EvidenceUnavailable`; runtime `NotRun`.
- **Blocker:** `readAuthority` implementation, authority provenance, exact scope/version/freshness and commit atomicity are not supplied.
- **Next pool:**
  - **Модернизация:** Host/CA + Core publication owner; dependency is a named versioned `readAuthority` provider contract. Nearest result is a source-owned mapping from callback outputs to PQ refusal states.
  - **Тестирование:** test owner; dependency is the approved provider contract and fixtures. Nearest result is fail-closed coverage for null/mismatch/cancellation/post-commit uncertainty, with results owned by the test chat.
