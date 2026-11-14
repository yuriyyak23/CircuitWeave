# EXT03 — Icarus differential RTL simulation (scoped raw observation)

**Baseline:** `CircuitWeave/main` commit `4457b4f7222b3325154365e43ca30092d0bd51d3` (PR #48/#49 merged). **Owner:** `CircuitWeave.Verification.External`. Status: **implemented source/negative fixtures; native execution NOT RUN until independently approved runtime pins**. This PR does **not** change Roslyn admission, Hardware Bindings, HWIR, HwComponent, IP qualification, ToolBridge, or independent verification authority.

## Implemented scope

- Explicit **Icarus Verilog fallback** (`iverilog` + `vvp`) with a separate two-tool configuration and injected `IExternalSimulationTransport`. Not the requested Verilator implementation: Verilator generated native executables need a newly approved executable-pin/child-dependency policy. No implicit fallback.
- Trust-restricted single pre-reviewed RTL file, one top, named flat input ports and **exactly one output** (1–64 bits), 1–4096 chronological independent vectors, explicit `` `timescale 1ns/1ps `` and a 1 ns sample delay (no implicit simulator default time units).
- Combinational 32-bit unsigned wrap and signed 32→64 sign extension; optional synchronous **posedge clk / active-high rst** with explicit clock/reset sample sequence. No general sequential protocol or memory semantics.
- Generated fixed-name SV test harness, fixed argv, optional VCD, inert cocotb 2.x test driver with canonical JSON vectors. The cocotb fixture is **not executed** by this adapter; running cocotb injects Python/VPI and requires a reviewed isolated runtime plus permission/environment controls. The driver is not a replacement for actual cocotb qualification.
- Strict C# recomparison of every observed value with independently supplied expected values; rejects X/Z, overwidth, malformed/extra/duplicate/missing lines, mutated source/RTL/harness, wrong tool binary/version transcript, exit != 0, truncation, cancellation, timeouts and bad/missing VCD. **Exit 0 alone never equals Matched.**
- `ExternalSimulationObservation.Status` values `Blocked | Mismatched | Matched` are **raw observations**, not `VerificationDisposition` or `VerificationEvidence`. No signing, promotion, Binding lock advancement, Golden C# equivalence, or independent source/trace authority.

## Immutable identity and stage accounting

`ExternalSimulationRequest` carries the exact SHA-256 of an approved source snapshot, a single RTL snapshot, canonical ordered vector plan, and explicit clock contract text/digest. The adapter rehashes source and RTL before tool use and after execution. It records SHA-256 for the generated SV harness, cocotb driver, Icarus compiled bytecode, optional VCD, stdout comparison report, plus per-stage tool binary SHA-256, exact argv, working directory, stdout/stderr bytes as captured UTF-16 strings and their UTF-8 digests, exit, truncation, and ToolBridge audit digest. Stage transcript digest is deterministic over the stage records; generated working directory itself is not a claimed immutable artifact store.

Four logical stages: `iverilog-version`, `vvp-version`, `iverilog-compile`, `vvp-execute`. Version output is pinned by SHA-256 of **stdout + LF + stderr**; the separately approved `ExactVersion` label must also appear verbatim in that pinned transcript. Neither check qualifies native child/helper binaries. Both native executable hashes, exact version transcripts, and the full installation dependency closure must be independently qualified before actual tool invocations are authorized.

Canonical plan is `ExternalSimulationDigests.Plan(scenario)`; the generated `cw_ext03_plan.json` is rehashed before and after execution, and its admitted UTF-8 size is bounded by 4 MiB. Binary hashes are lowercase hex SHA-256; inputs and expected outputs are fixed-width lowercase hex (no X/Z). `ClockSha256` covers `cw-ext03/clock-v1\n{mode}\n{contract}`. One RTL file SHA equals `RtlSetDigest`; multi-file set hashing is not silently inferred. Missing source-to-HWIR/lock linkage stays **BLOCKED** in the independent verification ladder.

### Tool invocation contract

The **host** must explicitly instantiate an `IExternalSimulationTransport` backed by the existing `PinnedProcessToolBridge` and approved binary/version pins. The test project has an isolated `BridgeTransport` example; production verification cannot reference ToolBridge directly without editing a forbidden `.csproj`. No second process executor is introduced.

The only permitted native argv patterns are (each argument passed separately to ToolBridge, with the tool ID registered to a canonical absolute executable path):

```text
iverilog -V
vvp -V
iverilog -g2012 -s cw_ext03_tb -o <approved-run>/simulation.vvp <approved-run>/candidate.sv <approved-run>/cw_ext03_tb.sv
vvp -n <approved-run>/simulation.vvp
```

No implicit PATH, shell, make, Python, network download, user-supplied command line, `-f`, `-y`, `-I`, VPI plugins, or automatic launch on project open. Timeout is configurable, default 20s per stage, maximum 5min; ToolBridge sets its own deadline/resource bounds. Captured stdout/stderr each <=262,144 characters; source and RTL each <=1 MiB; generated bytecode/VCD <=4 MiB. Working directory must be existing canonical absolute Linux path approved by host; generated run folder has user-only permissions. **It is not a sandbox:** hostile RTL may invoke simulator file I/O/system tasks; Icarus compiler itself may run internal helper binaries. Source, tools, dependencies and workspace must be trusted and the helpers closed under a separately reviewed BOM. A Python/VPI child-process runner cannot be enabled under this policy.

## Host / OS matrix

| Provider | OS | Status | Bound |
|---|---|---|---|
| Icarus `iverilog` + `vvp` | Linux | Source implementation; **NOT RUN** in this environment | Two pinned native binaries + version transcripts; reviewed native dependencies required |
| Icarus | Windows/macOS | **BLOCKED** | Existing ToolBridge's strict Linux policy; no unreviewed platform bypass |
| Verilator native generation/run | Any | **NOT IMPLEMENTED** | Generated executable and build-chain pinning beyond allowlist |
| cocotb 2.x Python/VPI | Any | **DRIVER ONLY / NOT RUN** | Out-of-process script/VPI environment, sandbox, child tool policy and separate license-BOM review |

## Tests and CI

Own test project: `tests/CircuitWeave.EXT03.Simulation` (standalone executable, no change to `.slnx`). Fake transport tests do **not** assert actual EDA functionality; they test: vector comparison, separate arithmetic oracle, sign extend, wrong RTL exit-zero, incorrect reset, X/Z, malformed/missing/duplicate trace, stdout spoof, compile failure, wrong pin/version, stale source/RTL, changed clock contract, missing VCD, timeout, output truncation and cancellation. `--real` configures a **genuine** `PinnedProcessToolBridge` adapter and tests good/wrong RTL and good/bad reset against Icarus, but only on a trusted host with fully qualified native runtime.

Commands for an approved .NET 11 (11.0.100-rc.2.26504.105 via `global.json`) host:

```sh
dotnet restore tests/CircuitWeave.EXT03.Simulation/CircuitWeave.EXT03.Simulation.csproj
dotnet build tests/CircuitWeave.EXT03.Simulation/CircuitWeave.EXT03.Simulation.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.EXT03.Simulation/CircuitWeave.EXT03.Simulation.csproj -c Release --no-build -- --unit
# --real only after reviewed pins below are configured, installed and dependency BOM qualified
dotnet run --project tests/CircuitWeave.EXT03.Simulation/CircuitWeave.EXT03.Simulation.csproj -c Release --no-build -- --real
```

Required `--real` environment (all mandatory; no guessed values): `CW_EXT03_IVERILOG_PATH`, `CW_EXT03_IVERILOG_SHA256`, `CW_EXT03_IVERILOG_VERSION`, `CW_EXT03_IVERILOG_VERSION_TRANSCRIPT_SHA256`, and the corresponding `CW_EXT03_VVP_PATH`, `CW_EXT03_VVP_SHA256`, `CW_EXT03_VVP_VERSION`, `CW_EXT03_VVP_VERSION_TRANSCRIPT_SHA256`. SHA-256 values must match native files and the exact `-V` stdout/LF/stderr transcript in the approved environment. Repository variables in `.github/workflows/ext-cw03-simulation.yml` are optional: when all absent, CI prints **NOT RUN** for native EDA; partial pins are **BLOCKED (exit 42)**; no EDA package is installed or fetched by CI.

### Executed checks in this authoring environment (2026-11-11)

| Check | Actual result |
|---|---|
| `command -v dotnet` | NOT FOUND; .NET 11 build and tests **NOT RUN** |
| `command -v iverilog`, `vvp`, `verilator`, `cocotb-config` | NOT FOUND; native tests and cocotb **NOT RUN** |
| `git ls-remote https://github.com/yuriyyak23/CircuitWeave.git refs/heads/main` | FAILED: DNS unavailable to local container; repository inspected and branch written via authorized GitHub connector |
| Github branch writes / file retrieval | SUCCEEDED via GitHub connector; **not a C# compile or EDA run** |
| GitHub Actions first PR head `32ee49d8`, workflow `ext-cw03-simulation` | **FAILURE** reported; step/log retrieval returned `BlobNotFound`, so root cause **UNCONFIRMED**, not test PASS |
| GitHub Actions later head `e7cee1fc`, workflow run `42911610496` | **FAILURE** reported; also six other workflows show failure. No build/test PASS has been established |

No PASS is claimed for unexecuted smoke/negative/native cases. Future CI run logs must supply actual inputs/digests, process exit codes, build and test output; successful fake tests cannot substitute for real simulation.

## Threat model, permissions, licenses, NOTICE and native BOM

**Attacker model:** untrusted workspace filelist/RTL, forged stdout markers, version substitution, swapped input, X/Z ambiguity, timeout and malformed trace. Mitigations: explicit source/tool hashes, narrow argv, exact sample count and index, C# vector comparison, per-stage output retention, bounded files/streams, ToolBridge kill/deadline on Linux. **Residual risks:** native helper binaries/shared libraries, malicious HDL system tasks, workspace file races and symlinked ancestors, privileged filesystem replacement, process tree escape, incomplete VCD parser, independent oracle attestation, cocotb embedded Python, and verifier integration. These are **out of scope**; do not run with untrusted source/workspace or claim verified proof.

**Supply chain / distribution:** no EDA binaries, Python packages, VPI libs or generated executable artifacts are vendored in this PR. New CircuitWeave files carry `SPDX-License-Identifier: GPL-3.0-only` consistent with repository `LICENSE` (final project redistribution terms require owner review). Icarus upstream repository marks its software GPL-2.0 family, with individual source notices often GPL-2.0-or-later; qualified installation license inventory is **not yet attached**. cocotb is BSD-3-Clause; Verilator (unused here) is LGPL-3.0 or Artistic-2.0. Commercial redistribution/legal compatibility of installed native dependencies is **NOT APPROVED**. Preserve upstream license texts/notices if eventually redistributing binaries; no such redistribution occurs here.

**SPDX SBOM ledger, pending runtime qualification**:

| Component | Origin | License | Selected version / executable hash | State |
|---|---|---|---|---|
| CircuitWeave new C#/generated driver | This PR | GPL-3.0-only | Git revision from PR | Included source only |
| Icarus compiler + helper `ivlpp`/`ivl`/libs | [steveicarus/iverilog](https://github.com/steveicarus/iverilog) | GPL-2.0 family (review exact build) | No approved version/hash/BOM yet | NOT RUN |
| `vvp` runtime + shared objects | Same Icarus installation | GPL-2.0 family (review exact build) | No approved version/hash/BOM yet | NOT RUN |
| cocotb 2.x + VPI/Python dependencies | [cocotb/cocotb](https://github.com/cocotb/cocotb) | BSD-3-Clause; dependency licenses separately | Not pinned | Generated driver only |
| Verilator | [verilator/verilator](https://github.com/verilator/verilator) | LGPL-3.0 / Artistic-2.0 | Not pinned | Not implemented |

**Upstream:** [Icarus](https://steveicarus.github.io/iverilog/), [cocotb docs](https://docs.cocotb.org/en/stable/), [Verilator](https://verilator.org/guide/latest/). This is an inventory of unresolved dependencies, **not an issued CycloneDX/SPDX package attestation**.

## Required follow-up outside EXT03 allowlist

1. A reviewed verification-project → ToolBridge production DI reference (currently prohibited outside `Simulation/**` and the test project) and independent evidence ladder adapter; keep raw observation separate.
2. A pinned, complete Icarus installation/SBOM, license notices, and trusted Linux runner (prefer sandbox with no network, strict mounts and native helper accounting).
3. Qualified cocotb Python/VPI runtime and/or a Verilator-generated-executable execution policy. Until then, cocotb launch and Verilator are **BLOCKED**.


## Post-merge review and corrective work — 2026-11-11

The original [EXT03 draft PR #63](https://github.com/yuriyyak23/CircuitWeave/pull/63) was merged at `7ed4a45188d951afc2ccd8d702d1fe60dd59ca75` despite GitHub Actions checks reporting **failure** on the original PR head. Connector access to Actions job logs for that head returned **BlobNotFound**; the exact failure cause is **not established**. This follow-up changes only EXT03-owned files; it does not weaken the independent verification ladder or promote raw observations to `VerificationEvidence`.

### Confirmed code defects and remediations

1. **Clock accuracy:** the original SV harness used `#1` without a `timescale`; this did not prove the documented 1 ns clock contract. The harness now emits `\`timescale 1ns/1ps` and drives reset/data before clock transitions. Clocked admission requires a reset rising edge preceding a later non-reset rising edge.
2. **Waveform path:** Icarus prints a specific `VCD info: dumpfile trace.vcd opened for output.` line on stdout. Previously the trace parser rejected the valid invocation as malformed. Exactly one such line is now accepted **only when VCD was requested**; all other extra stdout lines remain refused. Optional VCD validation now checks a bounded header, declared output width/symbol, an initial `#0` dump, recorded output value, and monotonic timestamps. This is **structural preflight, not VCD waveform equivalence**. An unsupported VCD variant remains Blocked.
3. **Fail-closed transport:** an uncategorized `OperationCanceledException` or an unexpected exception previously could escape instead of producing a raw `Blocked` observation. These now produce explicit diagnostics; late caller cancellation is checked before reporting Matched. Oversized output sets `Truncated=true` even if a transport did not set its flag.
4. **Input/command integrity:** the initial adapter did not re-check `cw_ext03_plan.json` after tool execution, used mutable argv in stage observations, and omitted the working directory from the transcript digest. The canonical generated vector fixture is now capped and rehashed before/after compile and execution; stage argv is read-only and the invocation transcript includes working-directory identity. SystemVerilog top/port identifiers are bounded, and symlink ancestors are refused for incoming paths.
5. **Native diagnostics and pin integrity:** nonempty compile stdout/stderr or runtime stderr now causes Blocked rather than treating a successful exit plus vectors as sufficient. `ExactVersion` must occur in the SHA-pinned `-V` transcript, not merely be arbitrary metadata. Native helper dependencies remain unqualified.

### Added negative/positive fixtures

Fake-transport tests additionally exercise: a legitimate VCD announcement + minimal valid VCD; unsolicited VCD announcement; forged header without declared output; clock sampled before reset; reset/data driven before `clk`; transport-side cancellation and late caller cancellation; excessive stdout; nonempty compile/runtime diagnostic streams; unbound version label; tampered `cw_ext03_plan.json`; overly long port identifiers; symlinked source parent. Real Icarus cases (when explicitly qualified) now include **X and Z runtime output refusals and an optional VCD run**, besides the previous wrap/sign-extension and mutated RTL/reset examples.

### Tool/CI evidence and remaining limitations

| Check | Observed status as of this audit |
|---|---|
| Private repository merged PR #63, main contracts and file diff | **CONFIRMED** through GitHub connector |
| Local `dotnet --info`, `dotnet build`, `dotnet test` / EXT03 console executable | **NOT RUN**: `dotnet` not installed in this container |
| Local `iverilog`, `vvp`, `verilator`, `cocotb-config` | **NOT RUN**: executables absent, no approved version/hash pins |
| Local `git ls-remote ... refs/heads/main` | **FAILED (exit 128)** due to DNS resolution; connector used for exact main ref and edits |
| Original PR #63 ext-cw03-simulation CI, run `42911767073` | **FAILURE** reported; job logs unavailable (`BlobNotFound`) |
| Corrective PR .NET11 build/negative fixtures/native tests | **UNVERIFIED** unless an external CI job succeeds and reports exact logs |

The output-stream hashes from `IHardwareToolBridge` are SHA-256 of the UTF-8 re-encoding of its decoded .NET `string` stdout/stderr, **not a byte-for-byte hash of the original native stdout/stderr bytes**. Byte-exact native stream evidence would require an approved ToolBridge contract change **outside this package's allowlist** and is therefore **BLOCKED**, not claimed as complete. The `ArtifactDirectory` paths point at mutable working files, not an immutable evidence archive. Any source→lock→HWIR→RTL proof, independently qualified Golden oracle and evidence promotion remain owned exclusively by the independent verification ladder.

**Readiness gate:** keep the corrective PR as draft until .NET 11 compilation, all negative fixtures and actual pinned Icarus good/wrong RTL/reset/X/Z/VCD tests are independently confirmed. Neither Icarus helper-binary/license closure nor cocotb/Verilator runtime qualification is achieved by the changes above. Do not infer production suitability or verification authority from the presence of a positive unit fixture.

## Local WSL follow-up (2026-11-13)

This dated local run supersedes earlier `NOT RUN` statements for the author's environment only; it does not establish CI status or a general runtime qualification. Ubuntu 26.04.1 LTS was installed as WSL2 after virtualization was enabled and Windows rebooted. Ubuntu packages `iverilog` 12.0-3 and `libicu78` 78.2-2ubuntu1 were installed. A linux-x64 self-contained test host was published from Windows .NET SDK 11.0.100 into a temporary directory and run as root inside Ubuntu WSL. The two selected executables were `/usr/bin/iverilog` SHA-256 `a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631` and `/usr/bin/vvp` SHA-256 `e0a087a4906d5a9cd1b0b85c9b4c2081704c2c9bcd94f224437fc56b15fc440d`; their respective `-V` stdout + LF + stderr hashes were `fc2566f80b00f7244ecc23714e412fd6383ffb88a413a308684a46c1b4e4bab9` and `81884780e461a25aaf04d5a2e573c35157408eea86555652183c3752d6b33dc5`.

`dotnet publish tests/CircuitWeave.EXT03.Simulation/CircuitWeave.EXT03.Simulation.csproj -c Release -r linux-x64 --self-contained true -p:UseAppHost=true -p:PublishDir=<temporary-linux-output>` succeeded. Running the apphost in WSL with `--real` executed actual pinned `iverilog`/`vvp`: **8/8 PASS** (correct wrap, sign extension, clock/reset; wrong arithmetic/reset are mismatches; X/Z are Blocked; real VCD generation and bounded validation). Running the same Linux apphost without `--real` executed the fake-transport suite: **35/35 PASS**. A native Windows invocation is not applicable because the provider deliberately refuses non-Linux hosts; symlink-fixture creation on Windows also needs its own privilege. An earlier Windows-host run was therefore not counted as a test result.

The native run exposed an actual Icarus 12 stdout footer from `$finish` that strict `ParseTrace` correctly refused. The generated fixed harness now ends with `$finish_and_return(0)`, experimentally preserving exit zero and the framed trace without that informational footer. This is a narrow harness compatibility fix. The eight real cases still use hand-authored bounded RTL fixtures: they are **not** producer-generated Golden AddWord RTL or proof of C#→HWIR→RTL equivalence. Root-owned executable policy passed for these system binaries, but helper executable/shared-library closure, privileged mount changes and hostile RTL isolation remain outside qualification; cocotb remains unexecuted.
