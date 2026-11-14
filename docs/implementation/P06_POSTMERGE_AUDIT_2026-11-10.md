# P06 post-merge corrective audit — 2026-11-10

## Baseline and non-overlap

Original [P06 PR #29](https://github.com/yuriyyak23/CircuitWeave/pull/29) merged. Re-audited fresh `main` `85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e`, including all P06-owned implementation, contracts, trace comparers, dedicated console smoke, and workflow; read P02/P03/P07 integration contracts without editing them. This follow-up is restricted to `VerificationContracts.cs`, `IndependentLadder/**`, dedicated `tests/CircuitWeave.P06.VerificationLadder/**`, and this P06 document. No files in `Formal/**` or other pools are modified.

## Audit findings and decisions

| Severity | Finding on merged P06 | Corrective method | Negative / mutation test | Gate |
|---|---|---|---|---|
| Critical | Self-reported `{"Verdict":"proven"}` JSON from any locally pinned process could become `BoundedFormal Passed`/RTL equivalence without independent verification | `IndependentVerificationRunner.RunAsync`: require separately injected `IIndependentStageAttestationGate`; verify stage, source, lock, oracle, HWIR, RTL, target, command/output/artifact hash, exact bound/scope; new `HWV0619` | `ForgedProofTool` returns correctly formatted fake proof; no gate or mismatched attestation => Blocked; fixture-only valid gate checks handshake | No production PASS solely from a process exit or JSON claim |
| High | `IGoldenHardwareOracle` could be unrelated to `OracleSourceFile` despite matching SHA of that *separate* file | `IIndependentOracleProvenanceGate`; new `HWV0620`, binds oracle source, exact source body, binding ID and symbol | Missing and wrong-source fixture gate => GoldenVectors Blocked | Real Golden code/source authority must be qualified separately |
| High | A fabricated `VerificationLadderResult.Disposition=Passed` could serialize even though mandatory evidence was Blocked | `VerificationLadderResult.RequiredStages` and deterministic terminal recomputation in `ImmutableVerificationEvidence.Serialize` | Forged Passed, omitted required set => HWV0617 | No contradictory published PASS |
| High | DI trace comparator could return a freshly checksummed fake PASS while actual retire/clocked traces disagree | `IndependentVerificationRunner.Adopt` recomputes with bounded built-in reference comparers; compare stage, disposition, diagnostic, reason and digest | Forged retire PASS on SMT mismatch, forged cycle PASS on clock-domain mismatch => HWV0617 | Self-checksums do not confer independent authority |
| Medium | `ReadPinnedFile` trusted a preliminary length before unbounded `ReadAllBytes`, and lock was read via unbounded `File.ReadAllText` | Streaming SHA with 16 MiB hard budget, bounded strict UTF-8 lock read at 4 MiB, workspace root symlink refusal | Oversized lock and existing source/RTL mutation smoke | Bounded, fail-closed input handling |
| High | Custom simulator adapter could claim the existing pinned input RTL as a newly generated output artifact | `IndependentVerificationRunner.CheckToolRun` rejects input/output path aliasing for all DI tools | `InputReplaySimulator` has perfect paired values but only recycled RTL as output => HWV0608 | Nonempty *separate* tool artifact required |
| Medium | Nonzero tool exit with multibyte UTF-8 stderr could throw an unrelated string slicing exception | `PinnedProcessVerificationAdapter` bounds decoded *character* length | Script emits UTF-8 `ééé`, exits 7; exact diagnostic retained | Fail closed with stable tool-error reason |
| Compatibility | Root evidence envelope gained mandatory stage and authority fields | Explicit `cw.verification.evidence/v2` schema and v2 SHA domain | Dedicated replay asserts v2 schema and requiredStages | Older v1 consumers must migrate/fail closed; no silent v1 shape widening |

## Existing P06 behavior retained

- Source→binding lock freshness still calls P02-owned `HardwareBindingLockCodec.RequireCurrent`, without editing the P02 implementation.
- HWIR source-origin and scalar semantic validator still run fail-closed; no extension of the hardware language profile or implicit clock/memory support.
- RTL vector pairing, tool binary SHA, exact argv, nonempty output artifacts, final provenance replay, immutable no-overwrite JSON publication, and deterministic per-stage evidence remain.
- Clocked cycle and retire/memory-effects comparisons remain **separate** from software VLIW scheduling.
- All mandatory formal/RTL-equivalence stages are **Blocked** unless independently qualified. P07 already exists in main, but binding its Yosys SAT proof to the P06 attestation and P02 acceptance gate still requires a separate serial integration step. We do not claim that this PR automatically integrates P07.

## Acceptance commands

```bash
git fetch origin main
git diff --name-only origin/main...HEAD
dotnet --info
dotnet restore tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj
dotnet build tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj --no-build --no-restore -c Release
```

CI is the existing dedicated `.github/workflows/cw-p06-verification.yml`; it is not modified by this PR.

## Run log / limitations

- Local git clone/fetch, local restore/build/test: **NOT RUN** (sandbox has no outbound GitHub resolution or .NET executable). Branch created from exact verified `main` commit via GitHub connector.
- Initial corrective [CI run 42806857650](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42806857650): restore/build **PASS**, new adversarial proof fixture smoke **RED** (fixture mistakenly used literal backslash sequences instead of canonical NUL/newline separators). The fixture was corrected at `5f71bbd`; subsequent head CI must be reported from the actual run, never inferred.
- Exact v2 JSON validation intentionally differs from P06 v1; consumers are **NOT** automatically upgraded by this PR.
- No live CIRCT/Icarus/Verilator, P07 Yosys SAT, CPU-wide Golden retire oracle, or target signoff run in this PR: **NOT RUN**.
- **SHA-256-only evidence remains tamper-evident, not cryptographically authenticated.** External trust is explicitly represented by separately qualified authority interfaces; arbitrary injected test gates do not count as genuine qualification.
- Tool process bounds are timeout and stdout/stderr/artifact size only; OS-level CPU/RAM containment and physical tool identity require separate qualified ToolBridge/host integration. Local path checks do not eliminate all TOCTOU possibilities in a hostile shared workspace.

## Go / No-Go

**GO only after green dedicated CI:** P06 contract-level negative/mutation gates, sealed mandatory stage list, guarded oracle and tool authority, bounded trace comparers and immutable fixture evidence.

**NO-GO:** production source→RTL equivalence, formal proof, accepted RTL, P02 verified binding, FPGA/ASIC target qualification and full HybridCPU. The P07/P02/P08 orchestration integration remains serial, outside this isolated correction.
