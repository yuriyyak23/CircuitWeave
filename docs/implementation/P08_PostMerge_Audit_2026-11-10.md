# P08 post-merge audit and acceptance hardening (2026-11-10)

## Provenance and scope

Audit of merged [P08 PR #26](https://github.com/yuriyyak23/CircuitWeave/pull/26),
merged at 2026-11-10 09:42:40Z (merge commit
`ebf3a4e4d9e0b2df316342fb34e5c58917d879ec`).
This corrective draft branch is based on the then-current CircuitWeave
`main` `85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e`.
All edits are under the P08 allowlist. Other repositories and core
P02/P06/P09 files remain read-only.

## Findings and corrective acceptance matrix

| Severity | Audit finding / requirement | Corrective method | Regression / mutation test | Acceptance gate |
|---|---|---|---|---|
| High | P08 RTL SHA algorithm was incompatible with P06 `ImmutableVerificationEvidence.HashFiles` | `ComputeRtlSetDigest` now hashes sorted `path + NUL + sha256 + LF`, matching P06; no new format invented | Fixed independent literal digest and permutation replay assertion | GO for P06-compatible identity only |
| High | P06 reports all 11 stages with optional `NotRun`, but P08 incorrectly refused any `NotRun` and forwarded it to P02 | `ValidateLadder` requires complete authentic envelopes, accepts optional `NotRun` (no proof credit), requires seven P06 mandatory scalar stages and forwards only mandatory `Passed` entries | P06-shaped synthetic fixture, missing/NotRun mandatory, forged result and replay | GO for stage policy normalization within P08; no claim of real proof |
| High | A verifier or gate could mutate RTL between the preflight and accepted promotion | `ExecuteAsync` freezes backend files before validation, rechecks workspace bytes after ladder **and** after gate, revalidates session/manifest/lock/target after gate, and checks cancellation immediately before promotion | RTL mutation during ladder and gate, cancellation during gate | GO for bounded fail-closed mutation detection, not an OS sandbox |
| High | P08 ignored P06 `LockDigest`, `TargetDigest`, authentic evidence ID and tool binary pins | `ValidateLadder` binds every reported record to session lock, exact target, source/IR/RTL/toolchain and `ImmutableVerificationEvidence.IsAuthenticId`; external tool stages require pinned executable SHA, output SHA, exit 0 and tool version | Resealed stale lock/target mutations; missing tool pin; mutation of external stage/ID | GO for identity checks; P02 remains sole independent promotion authority |
| Medium | P06 GoldenVectors runs a managed oracle, not an external CLI; P08 incorrectly demanded command line and exit status | `ValidateLadder` checks pinned oracle and input digest for GoldenVectors; command checks apply only to actual external stages | Complete P06-shaped oracle fixture without CLI is accepted only with strict synthetic gate | GO for stage-specific truthful semantics |
| Medium | Accepted path did not compare source SDK/language/profile or backend target family against manifest and target | `ExecuteAsync` authorization rejects SDK/language/profile/family drift | Target-family and SDK mismatch negative cases | GO for exact pinned input screening |
| Medium | RTL relative paths could differ across Linux/Windows (backslash, colon, case-colliding paths), and P08 allowed 256 files while P06 only allows 128 | `ValidRtlFiles` rejects separators and ambiguous names, case-insensitive duplicates and bundles above 128 | Windows-style path, backslash, case collision and 129-file bundle refusals | GO for deterministic portable path set |

### Method coverage

- `CompileAsync` and `ResearchCandidateAsync`: unchanged candidate-vs-accepted contracts; no partial promotion, no evidence gate on candidate research; existing positive/negative tests retained.
- `ExecuteAsync`: exact source SDK and backend target pins, frozen artifact files, post-verification and post-evidence snapshots, in-flight manifest mutation refusal, cancellation precedence, complete mandatory stage subset forwarded to gate.
- `ValidateLadder`: checks P06 authentic evidence records including optional NotRun and real external proof metadata; refuses changed digests despite recomputed evidence IDs.
- `TryRequirements`: all seven P06 mandatory scalar stages are required; no permissive legacy alias acceptance without independently qualified mapping.
- `ComputeRtlSetDigest`: byte-identical with P06 canonical RTL file set (not a semantic proof).
- `ValidRtlFiles`: safer cross-platform portable paths, aligned 128-file P06 bound.

## Integration blockers: deliberately not fixed outside P08

1. **INT-04 / INT-05 P02 ↔ P06 policy mismatch:** P02
   `BindingEvidenceRules` currently requires authoring labels
   `exact-identity`, `golden-vectors`, `rtl-simulation`,
   `negative-refusal`; P06 `IndependentVerificationRunner` expects
   `VerificationStage` enum names and mandates `BoundedFormal` and
   `RtlEquivalence`. No mapping for `negative-refusal` is available in
   the owned P08 files, and P02 requires manifest-provided per-stage
   evidence IDs different from P06's content-addressed IDs. Unknown labels
   still refuse. A **separate serialized integration PR** must introduce
   an explicitly qualified mandatory proof/negative-refusal adapter without
   weakening either gate. Synthetic accepted smoke is never a real end-to-end GO.
2. **Legacy ToolBridge smoke contract:** merged P08 returns all seven stages
   with future `NotRun`. The shared
   `tests/CircuitWeave.ToolBridge.Smoke/Program.cs` still asserts
   `outcome.Stages.Count == 1`. The PR #26 final-head global
   [net11-scaffold](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42749492166)
   failed on this outdated assertion, after successful compilation. This
   file is owned by another workstream and **not edited**. The serial
   integration owner should update that smoke to inspect explicit stage
   records instead of removing P08 NotRun semantics.
3. **Session immutability is observational, not OS-enforced.** P08
   rehashes RTL before/after external calls. Stronger race-free file handles,
   read-only published snapshots, canonical target/workspace ownership
   and cross-project adapter wiring need serial INT-04. P08 does not claim
   that a file read is an immutable operating-system attestation.

## Reproduction / actual run log

These commands are in the dedicated
`.github/workflows/cw-p08-orchestration.yml` (modified scope here is limited
to P08 sources/tests/docs; the existing workflow is reused):

```sh
dotnet --info
dotnet restore tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj
dotnet build tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj --no-build -c Release
dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj --no-build -c Release
```

Local environment: `dotnet` **not installed**; direct local Git remote
`git ls-remote` DNS failure. Thus local restore/build/run and full solution
build **NOT RUN**. GitHub connector was used to read live SHA, inspect CI
and commit to the isolated draft. No actual toolchain / Golden ISE /
CIRCT / waveform equivalence was run for this audit. Update this section
and the PR body after checking the **actual corrective-head** CI, with
`NOT RUN` for anything not executed.

**Decision:** GO for a bounded corrective P08 review *only if P08 CI is green*.
NO-GO for production `Accepted=true` integration until qualified P02/P06
policy and immutable backend→ladder linkage exist.
