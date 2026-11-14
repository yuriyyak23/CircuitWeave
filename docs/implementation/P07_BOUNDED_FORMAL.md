# P07 — Independent bounded combinational formal adapter

**State:** implemented in an isolated branch; **NO-GO until an actual green externally pinned solver run with SAT and UNSAT and captured VCD**, plus integration INT-05 for accepted bindings. No edits outside P07 file ownership.

## Precise boundary

The new `CircuitWeave.Verification.Formal.BoundedCombinationalFormalVerifier` implements the **existing** `IHardwareFormalVerifier.VerifyAsync(HwValidatedDesign, string rtlDirectory, string propertySet, CancellationToken)`, without altering `VerificationContracts.cs`, ladder, bindings gate, backend, SDK pins, project/solution or shared workflows.

The prover compares a **separately provided** `candidate.sv` to a deterministic reference Verilog generated from independently admitted typed HWIR. Yosys elaborates actual candidate RTL, validates its topology/cell kinds/ports, creates a formal `miter -equiv`, and runs **real Yosys SAT** with `sat -prove trigger 0` over all possible 2-state combinations. An UNSAT miter returns `Passed` for **exact combinational HWIR↔RTL bit equivalence only**. SAT returns `Failed` with real counterexample VCD, never `Passed`. This is not vector sampling, synthesis-only equivalence, sequential induction, C# method proof, source-closure admission, complete architectural behavior, or FPGA/ASIC qualification.

Supported: one module, 1–32-bit 2-state unsigned/signed bits, at most 16 data ports, 128 HWIR nodes, zero latency, wrap/no faults, uninstantiated combinational graph with HWIR add/sub/bitwise ops, trunc/zext/sext/bitcast and constants. RTL elaboration accepts only bounded explicitly whitelisted Yosys combinational cells (see code); unknown cells, non-zero states, memories, X/Z/unresolved nets, missing drivers, hierarchy and width mismatch block. Candidate Verilog is restricted to one module without macros, procedural/clocked constructs or arbitrary system tasks.

Reference Verilog is a translation of admitted HWIR, not an independent functional source oracle; bugs in the reference translator are an explicit residual risk. The stored `source.snapshot` and `target.snapshot` are immutable bytes with matching declared SHA-256. The `SourceIdentitySha256` must match the validated HWIR primary origin identity; this does **not** by itself establish that the provided source snapshot has an independently authenticated closure/assembly or that the target is qualified. For candidate-only scope, the target file may be a generic demo target. The property list must be exactly *all* declared output ports, not a selected easy subset.

No attempt is made to consume/modify the shared verification ladder, `HardwareBindingEvidenceGate`, source interpreter, lock, full CPU, or sequential path. Integrate later in **INT-05** (P02 + P06 + P07) with externally verified source/lock/target and artifacts. Until then `VerificationDisposition.Passed` is merely a **local adapter result**, never accepted RTL.

## Typed independent invocation and input protocol

Construct `FixedFormalToolRegistry(new FormalToolPin("yosys", absoluteExecutable, externallyPinnedSha256, exactVersionOutput))`; never compute the expected SHA from the executable being verified in the same run. The verifier independently rechecks the executable SHA-256 before/after process calls and compares exact `yosys -V` text. No command shell is used; all Yosys scripts, generated Verilog, outputs and VCD reside under an isolated single-run directory.

The `propertySet` argument is UTF-8 JSON serialized as `BoundedFormalPropertySet`:

```json
{
  "SchemaVersion": "cw-p07/formal-v1",
  "SourceSha256": "<64 lowercase hex>",
  "SourceIdentitySha256": "<HWIR primary origin identity SHA-256>",
  "HwirSha256": "<freshly revalidated scalar HWIR digest>",
  "RtlSha256": "<SHA-256 of candidate.sv>",
  "TargetSha256": "<SHA-256 of target.snapshot>",
  "OutputPorts": ["y"]
}
```

The caller places exactly `source.snapshot`, `target.snapshot`, `candidate.sv` into `rtlDirectory`; each is verified against the corresponding property-set digest before invoking external tools. Evidence ID binds schema, source/HWIR/RTL/target/tool hash/version and *exact property-set JSON bytes*; full output property set is checked against actual HWIR outputs. Toolchain digest includes pinned SAT executable/version and target snapshot. Proof artifacts are written under `rtlDirectory/cw-p07-artifacts/<evidence-id>/` using create-new ledger semantics: `source.snapshot`, `target.snapshot`, `property-set.json`, `reference.sv`, `candidate.sv`, `elaborate.ys`, `candidate.json`, `proof.ys`, `yosys.*.log`, `counterexample.vcd` on SAT and `evidence.json` listing file SHA-256. `VerificationEvidence.ArtifactDigest` is SHA-256 of that ledger. A second run in the **same** directory is refused to avoid rewriting evidence; deterministic replay uses separate input directories and compares the same IDs/reference/SHA pins. The solver version and SHA are recorded in the artifact ledger.

Execution uses a 30-second default, hard maximum 2 minutes per process, 512 KiB captured output, 1 MiB RTL/source file limits, 64 KiB target limit, and cancellation with process-tree kill. A tool failure, timeout, cancellation, hash mismatch, missing or unsupported solver, unexpected SAT text or missing counterexample **cannot** yield `Passed`. This still assumes filesystem/workspace integrity, a trusted external tool-pin authority, and trusted GitHub runner; hash-before/after cannot defeat a privileged live binary replacement attack.

## Stable refusal diagnostics

| Code | Meaning / disposition |
|---|---|
| HWF0700 | Malformed arguments/property-set → Blocked |
| HWF0701 | Fresh HWIR semantic admission or digest mismatch → Blocked |
| HWF0702 | Out-of-profile width, nodes, ports, cycles/reference op → Blocked |
| HWF0703 | Source/RTL/target snapshot or primary source identity mismatch → Blocked |
| HWF0704 | Missing/partial property coverage or invalid ports → Blocked |
| HWF0705 | RTL structural, 4-state, sequential, cell/hierarchy refusal → Blocked |
| HWF0706 | Real Yosys RTL elaboration/check fails → Blocked |
| HWF0707 | Missing/unregistered/unlaunchable pinned prover → Blocked |
| HWF0708 | Executable SHA or version mismatch → Blocked |
| HWF0709 | Bounded process timeout or excessive output → Blocked |
| HWF0710 | Ambiguous solver verdict/missing counterexample → Blocked |
| HWF0711 | Cancellation → Blocked |
| HWF0712 | Immutable evidence collision on replay within same directory → Blocked |
| HWF0713 | IO/JSON/process error → Blocked |
| HWF0714 | Real SAT counterexample found → **Failed** |

## Requirement → method → test → gate

| Requirement | Implementation | Positive / negative / mutation | Acceptance |
|---|---|---|---|
| Contract-preserving implementation | `BoundedCombinationalFormalVerifier.VerifyAsync` | 8/32-bit external RTL equality; stale source/RTL, malformed JSON | Fresh digest admission and full output list required |
| Real exhaustive combinational proof | `ReferenceVerilog` + `miter` + `sat -prove` | UNSAT add8/add32; SAT add→sub and sign-bit flip | Exact solver output and SAT VCD required |
| 2-state no hidden registers/memory | `SafeRtlSurface`, `VerifyElaboratedRtl`, HWIR admission | Sequential `always`, four-state RTL constant and HWIR four-state | Fail closed HWF0701/HWF0705 |
| External qualification | `FixedFormalToolRegistry`, `FormalProcess.CheckPin` | Registered solver; missing and stale SHA | Exact binary SHA + `-V` match |
| Bounded execution | `FormalProcess.RunAsync` | Timeout zero, cancelled token, output limit | Never return Passed on failure |
| Digest-linked evidence | `Ledger`, `HashFile` | Artifact ledger/witness digest, mutated RTL, replay in new workspace | CreateNew ledger, stable identity |
| No whole-CPU claims | adapter result scoped to `BoundedFormal` only | No sequential/CPU assertions | **INT-05 deferred**, not accepted |

## Reproducible commands

```bash
dotnet --info
dotnet restore tests/CircuitWeave.P07.Formal/CircuitWeave.P07.Formal.csproj
dotnet build tests/CircuitWeave.P07.Formal/CircuitWeave.P07.Formal.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P07.Formal/CircuitWeave.P07.Formal.csproj -c Release --no-build -- --unit
sudo apt-get install -y yosys
/usr/bin/yosys -V
sha256sum /usr/bin/yosys
export CW_P07_YOSYS_PATH=/usr/bin/yosys
export CW_P07_YOSYS_VERSION='<externally reviewed exact yosys -V output>'
export CW_P07_YOSYS_SHA256='<externally reviewed 64-char SHA-256 of approved executable>'
dotnet run --project tests/CircuitWeave.P07.Formal/CircuitWeave.P07.Formal.csproj -c Release --no-build
```

In CI, `.github/workflows/cw-p07-formal.yml` installs actual Yosys, verifies the exact externally reviewed repository-variable pins `CW_P07_YOSYS_VERSION` and `CW_P07_YOSYS_SHA256` and runs real tests. **Unset pins fail CI with HWF0707/exit 42 (documented BLOCKED)** instead of silently self-pinning whatever apt installed. After security review the maintainer must register both values; changes to the runner's installed binary correctly block and require requalification. CI uploads the proof directory (including real witness VCD).

## Run log / qualification status

- Verified upstream main before branch creation: `4119439cbab0836d0452a81becd530c663b81887`.
- GitHub open PR discovery: none at branch creation.
- Actual local `git fetch`: **NOT RUN** — private remote inaccessible from execution container; branch instead created by GitHub connector at this exact main commit.
- Actual local `dotnet --info`, restore, build, smoke and dotnet test: **NOT RUN** — container has no `dotnet` executable.
- Actual local `yosys -V`, SAT/UNSAT, negative witness: **NOT RUN** — local Yosys unavailable. No formal success claimed.
- Initial push workflow checks failed during workflow validation (no jobs): [run 42748979647](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42748979647). Root cause: unavailable `runner.temp` context used at job-level `env`; moved it to step-level in commit `39d73f3e888cbb71c86b286e22e81954c814fb00`. The corrected [workflow run](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42749286810) entered the queue; that is **not** proof execution.
- Full solution build: **NOT RUN**.
- Head SHA and GitHub Actions run links: record from actual PR and CI after opening. A successful host build alone is not proof.

**Go/No-Go:** NO-GO pending pinned real solver run showing 8/32-bit UNSAT and two genuine SAT witnesses, plus non-overlapping ownership audit; **always NO-GO** for complete CPU, sequential equivalence, or accepted binding until serial INT-05.
