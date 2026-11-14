# P08 — Candidate research and evidence-gated orchestration

## Scope and authority

Branch: `feat/cw-p08-orchestration-acceptance` from current `main`
(`4119439cbab0836d0452a81becd530c663b81887`, verified 2026-11-10).
Repository: **yuriyyak23/CircuitWeave only**.
Target: independently reviewable draft PR, **not auto-merge**.

Bounded hardware profile for the accepted path: **one v0.2 locked, exact-source
scalar combinational binding** with fully owned source closure and separately
provisioned session. Clocked/memory/external IP and multi-binding locks refuse
acceptance until explicit serial integration. Candidate research is not limited
to a `verified` manifest status, but is still subject to exact resolver and
safe typed IR/backend checks.

Changed paths (exclusive P08 allowlist):

- `src/CircuitWeave.Orchestration/HardwareCompilationCoordinator.cs`
- `src/CircuitWeave.Orchestration/CompilationContracts.cs`
- `src/CircuitWeave.Orchestration/BuildSession.cs`
- `tests/CircuitWeave.P08.Orchestration/{Program.cs,CircuitWeave.P08.Orchestration.csproj}`
- `.github/workflows/cw-p08-orchestration.yml`
- `docs/implementation/P08_Orchestration_Acceptance.md`

No change to P09 planning or execution, P00 backend, P02 binding
resolver/gate, P05 frontend, P06 ladder or global build files.

## Method → requirement → test → gate matrix

| API / method | Requirement and implementation | Positive / negative / mutation smoke | Go / No-Go |
|---|---|---|---|
| `IHardwareCompilationCoordinator.ResearchCandidateAsync` / coordinator implementation | Returns `HardwareCandidateResearchResult` only; proposed accepted as research; lock, independent ladder and gate explicitly NotRun; no acceptance field | proposed candidate with compiler fakes, no gate calls, unqualified code `CWO0800` | GO for unqualified research with working adapters |
| `CompileAsync` | Only `Promoted=true` after complete stages and independent gate; refusal returns no promoted artifact | synthetic accepted, proposed/blocked refusal, missing lock, evidence-gate refusal | NO-GO against current production adapters |
| `ExecuteAsync` authorization | Full v0.2 singleton manifest and lock, verified status, target, toolchain, session, source-input pins; no unknown semantics | proposed, blocked, null lock, null manifest, stale target/session | NO-GO when lock/target are unavailable |
| `ExecuteAsync` resolver transition / `SameClosure` / `MatchesSource` / `SameDigests` | Exact identity, source and symbol digests, independent owned-body closure; `HardwareBindingLockCodec.RequireCurrent` reconstructs lock after admitted resolution | synthetic complete source; changed symbol digest mutation; refusal | NO-GO if resolver is stub or source drifts |
| `ExecuteAsync` source and IR transitions | Admitted Roslyn symbol and language profile, accepted validated IR and canonical digest; no diagnostic errors | positive strict fake; frontend exception; malformed IR guarded by code | NO-GO without real P03/P05 admission |
| `ValidRtlFiles` / `ComputeRtlSetDigest` | Bounded .sv set (max 256, 10 MB/file), safe relative path, nonempty content, exact file sha, order-independent SHA-256 file-set identity | valid file, empty result, tool failure, mutated bytes/digest, deterministic replay | Candidate-only until real CIRCT |
| `MatchesWorkspace` | No promotion of in-memory-only RTL; exact bytes must exist under isolated workspace, no symlinked path traversal | byte mutation on disk refuses | NO-GO when backend writes outside session |
| `TryRequirements` / `ValidateLadder` / `ProofLevel` | Nonempty recognized mandatory policy, base SourceIdentity + HardwareAdmission + CanonicalHwir + RtlEquivalence, all required stages present, passed, unique and linked to actual source/HWIR/RTL/tool hashes; RTL check needs external command + exit 0 | complete synthetic ladder; bogus Passed with no evidence, wrong digest, missing command, NotRun mutation | NO-GO until independent ladder P06 |
| `State.Refuse` / `Complete` / `AddDiagnostics` | Exactly seven stage records, later stages remain NotRun, no generic Completed-as-proof text, stable error codes | stage exception, timeout, blocked, replay | GO for auditable sequencing |
| `HardwareBuildSession.Validate` / `IsSha256` | Existing directory, safe leaf session ID, pinned sha hashes, full toolchain and non-reparse directory ancestry | proper session, stale session target digest | GO for bounded workspace input admission (not OS sandboxing) |

**Important:** the positive acceptance smoke intentionally injects *strict, synthetic*
resolver/frontend/validator/backend/ladder/evidence-gate doubles. The gate verifies
exact evidence IDs, SHA-256 pins and lock; it refuses by default. It proves only
that the orchestration does not skip a step. It is **not** evidence of C# ↔ RTL
equivalence, of an invoked CIRCT executable, or of a qualified target.

## Diagnostic codes

| Code | Refusal or status |
|---|---|
| `CWO0800` | candidate unqualified (warning) |
| `CWO0801` | binding status/identity/backend denied |
| `CWO0802` | incomplete/stale/reconstructed lock |
| `CWO0803` | missing/stale/untrusted workspace, toolchain, target or input digest |
| `CWO0804` | unresolved source identity / owned closure |
| `CWO0805` | frontend admission failed |
| `CWO0806` | HWIR validator refused |
| `CWO0807` | RTL failed, empty, mutated or workspace mismatch |
| `CWO0808` | mandatory independent ladder evidence invalid |
| `CWO0809` | independent evidence gate refused |
| `CWO0810` | stage implementation exception |
| `CWO0811` | stage timeout without user cancellation |
| `CWO0812` | unknown/missing/duplicate verification policy stage |

Caller-requested cancellation throws `OperationCanceledException` and cannot
create a success artifact. Other stage exceptions/implicit timeouts result in
fail-closed diagnostics with explicit pending NotRun records.

## Known strict bounds / deferred integration gates

1. **INT-04: P00 + P08 + P06.** Backend `IHardwareBackend.EmitAsync`
   does not take a workspace parameter, and `IHardwareVerificationLadder.RunAsync`
   only receives a string directory, not an immutable artifact bundle. P08
   requires backend files to be byte-identical on disk in the caller-supplied
   session. The serial integration PR must implement immutable artifact handoff,
   strict process tool pins, and ladder-to-backend linkage. No change to P00/P06
   files permitted here.
2. **INT-02: P01 + P02.** This P08 accepted path deliberately supports only
   a **singleton v0.2 manifest and lock** because the resolver API has one
   selected binding/closure, not a complete resolution map for other manifest
   entries. `HardwareBindingLockCodec.RequireCurrent` is used for that singleton.
   Multi-binding accepted work must be added in the later serial integration PR.
3. **INT-05: P06 + P07 + P02.** `VerificationEvidence` has source/HWIR/RTL/
   toolchain digests but no exact target digest, immutable snapshot reference,
   verification requirements enumeration or signed chain-of-custody. Binding
   lock + session pins are checked here; only the future independent gate can
   establish actual target, trusted commands and mandatory proof. Unknown
   `RequiredLadder` labels (including unmapped legacy policy tokens) refuse,
   rather than treating a string as PASS.
4. **Tool failures are not equivalence failures and build is not proof.**
   A successful `dotnet build`, CIRCT emission, linter, synthesis or test
   fixture alone does not establish semantic or cycle equivalence. No Golden
   ISE, HybridCPU-v2, Studio or external repository was modified.

## Reproducible run log

Environment available to this executor on 2026-11-10:
`git` found at `/usr/bin/git`; `dotnet` **not installed**;
attempting `git ls-remote https://github.com/yuriyyak23/CircuitWeave.git HEAD`
failed `Could not resolve host: github.com`. GitHub connected repository
API (with push permission) was used to read the exact current `main`,
create the branch from that SHA, and submit code.

| Check | Status |
|---|---|
| Read current `main` SHA and open PR list through GitHub | DONE; SHA above, zero open PRs before creation |
| `git fetch origin main; git switch -c ... origin/main` | NOT RUN locally (no DNS); equivalent SHA-pinned branch created remotely |
| `dotnet --info` | NOT RUN (`dotnet` unavailable locally) |
| `dotnet restore tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj` | NOT RUN locally |
| `dotnet build tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj --no-restore -c Release` | NOT RUN locally |
| `dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj --no-build -c Release` | NOT RUN locally |
| Independent process replay: same `dotnet run` again | NOT RUN locally |
| Full `dotnet build CircuitWeave.slnx` | NOT RUN locally |
| CIRCT / Icarus / Verilator / formal / Golden equivalence | NOT RUN; unrelated toolchains absent |
| P08 isolated GitHub Actions | See PR checks after CI is triggered; never infer green from workflow YAML |
| `git diff --name-only origin/main...HEAD` | Local command NOT RUN; GitHub compare API used for allowlist verification |

### Status and acceptance decision

- **Implemented:** explicit research-only candidate result, staged refusal, v0.2
  singleton lock/session checks, hash-checked RTL and mandatory evidence linkage,
  dedicated isolated smoke and workflow.
- **Blocked:** actual CIRCT/RTL command execution, independently attested source,
  lock evidence gate and complete ladder (P00, P02, P03, P05, P06).
- **Remaining:** CI smoke execution/review and **serial INT-04/05** wiring with real,
  hashed, immutable artifact snapshots and qualified target semantics.

**GO** to review the isolated orchestration contract. **NO-GO** to claim that
the repository currently emits or accepts verified RTL from real Golden source.
No auto-merge.
