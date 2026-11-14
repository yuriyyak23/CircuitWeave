# EXT12 — exact target descriptor gates (data-only scoped slice)

Status: **descriptor validation and raw report inspection implemented; native EDA NOT RUN and PPA NOT QUALIFIED**.
Base: CircuitWeave main `4457b4f7222b3325154365e43ca30092d0bd51d3` (PR #48/#49 merged).
Owner: `CircuitWeave.Orchestration.External`. Scope is exclusively EXT12; not an alternative HWIR, binding resolver, IP qualification, ToolBridge or evidence authority.

## Behavior and explicit boundaries

- `ExternalTargetDescriptorAdapter.Plan` freezes in-memory input buffers, computes SHA-256 for each role, checks exact netlist/constraint/library pins against request, requires a length-prefixed deterministic descriptor digest, checks named tool versions/executable SHA-256 syntax and strict ASCII absolute non-traversing paths (no control characters or shell metacharacters), and returns fixed **data-only** argv/scripts. Hashes attest only to *byte identity*, never correctness or trusted origin. Native binary existence/ownership, approved versions and real hashes are NOT validated here.
- FPGA mode: exactly `iCE40HX8K-CT256`, top/clock identifiers, integral 1–250 MHz frequency derived from an exact <=3-decimal clock period, restricted PCF `set_io` lines including clock. Expected Yosys JSON `netlist` SHA-256 is pinned. The future runner must synthesize from the pinned `rtl` and **compare emitted Yosys JSON bytes against that expected netlist before nextpnr**. The plan never assumes they match. Proposed Yosys `synth_ice40`; nextpnr `--hx8k --package ct256 --freq ...`; no programmer.
- ASIC mode: exactly `sky130:sky130_fd_sc_hd`, supplied gate `netlist`, single fixed-form clock SDC (arbitrary Tcl rejected) and a byte-pinned Liberty whose declaration must name the scoped `sky130_fd_sc_hd__tt_025C_1v80` nominal TT/25°C/1.8V corner. This remains only a lexical identity screen, not full Liberty parsing. Generated OpenSTA/OpenROAD read-only analysis scripts are **never run**, do not handle PDK/LEF/RC corners, parasitics, power rails, DRC/LVS or sign-off.
- `DescriptorOnlyTargetImplementationProvider` implements the existing `IExternalTargetImplementationProvider` SPI without changing its positional constructors. A valid plan yields `NotRun / CW-EXT12-NATIVE-RUNNER-NOT-APPROVED`; invalid inputs yield `Blocked`, no fake report/output hashes. No DI registration or automatic invocation.
- `ExternalTargetReportImporter.Inspect` checks report bytes, the complete `cw.ext12.plan.v2` structural fingerprint (target, clock, RTL/netlist, constraints, Liberty, proposed tool pins and steps), untrusted invocation digest syntax, complete annotation, nonnegative claimed worst slack and zero claimed unconstrained paths. Bad/missing/timing-failed reports yield `Blocked` or `NotRun`. Good *caller supplied* annotations are `ReportOnly / CW-EXT12-REPORT-UNATTESTED`, **not** independent parsed STA, accepted RTL or qualified timing closure. `IsQualifiedPpa` is always false.
- Output bytes and hashes of Yosys, nextpnr, OpenSTA, OpenROAD, area, placed-netlist and physical database are **absent** until a separately approved execution integration captures them. No power estimate or ASIC sign-off is claimed.

## Immutable input/output contract

Input roles:
| Flow | Roles | Target | Timing contract |
|---|---|---|---|
| FPGA | `rtl`, `netlist`, `constraints` (PCF) | `iCE40HX8K-CT256` | Clock PCF pin + exact derived --freq; timing closure NOT RUN |
| ASIC report | `netlist`, `constraints` (restricted SDC), `liberty` | `sky130:sky130_fd_sc_hd` | Explicit create_clock period and pinned Liberty; STA NOT RUN |

Each individual input has a 4 MiB cap; aggregate is 8 MiB; imported report cap 1 MiB. Bounded immutable plan exposes proposed roles/arguments/scripts and explicit FPGA RTL digest with SHA-256-based plan identity, **not executable authority**. The v2 fingerprint is reproducible by any caller; it detects stale/mutated plan fields, but is not a signature or native-tool attestation. A downstream approved runner must: materialize under a separately secured workspace; hash files after writing and after processing; pin full dependency closure + exact PDK corner/library revision; ensure generated output netlist matches expected digest before place and route; capture exact host/tool versions, binary hashes, output/report digests and bounded stdout/stderr; verify timing constraints/unconstrained endpoints from actual native outputs; then submit external raw evidence to the independent ladder. The current implementation does **none** of those unapproved execution steps.

## Threat model / approvals

Untrusted: RTL, JSON netlist, PCF, SDC, Liberty, all supplied tool-pin strings, timing summary, workspace and external reports. No implicit PATH resolution, shell, network download, plugin load, project-open auto-execution, process launch, FPGA flash/program or native Tcl interpreter is performed. Lexical absolute executable paths are *not* Linux filesystem trust checks. ToolBridge's root-owned Linux policy is required before any real native run, and its documented TOCTOU and lack of filesystem/process sandbox remain in scope. OpenROAD/OpenSTA Tcl and Yosys synthesis need separately reviewed fixed-script and workspace isolation; no user-supplied script runs. The plan includes no `openFPGALoader` step. Programming requires **separate explicit approval** and different work package.

Independent verification remains the sole evidence authority. Exit=0, parsed shape, positive caller-supplied slack, tool diagnostics and a successful CI smoke do not prove functional equivalence or physical closure.

## Version/digest, SBOM, SPDX and NOTICE

- Repo source: GPL v3 text from root `LICENSE`; SPDX expression for this repository-owned implementation: `GPL-3.0-only` (no `-or-later` assertion).
- Host: `global.json` requests .NET SDK `11.0.100-rc.2.26504.105` and SDK-style `net11.0`; no new NuGet dependency, no tool binary/PDK/lib bundled. Existing transitive dependencies are owned by repository dependency manifests and are **not** a native EDA SBOM.
- Native planned dependencies / **proposed, not resolved or approved**: [Yosys](https://github.com/YosysHQ/yosys), [nextpnr](https://github.com/YosysHQ/nextpnr), [OpenSTA](https://github.com/The-OpenROAD-Project/OpenSTA), [OpenROAD](https://github.com/The-OpenROAD-Project/OpenROAD). [openFPGALoader](https://github.com/trabucayre/openFPGALoader) is excluded (flash/program prohibited). No native executable path, binary SHA-256, native version or transitive library digest has been approved; synthetic hexadecimal pins in fixtures are **not installed binaries**.
- Potential future Liberty source: [sky130_fd_sc_hd](https://github.com/google/skywater-pdk-libs-sky130_fd_sc_hd). No PDK/Liberty corner, tech LEF, liberty contents or license artifact shipped here. Actual PDK provenance/redistribution rights and tool/PDK SPDX IDs must be checked against the *exact selected revisions* before use. A string mentioning `library (` is intentionally insufficient for semiconductor qualification.
- **NOTICE (this PR):** no third-party binary, Liberty, HDL, macro, generated artifact or dataset is redistributed. Therefore no third-party copyright notice files are added. For a native-enabled PR, produce SPDX SBOM per tool/library/dependency revision and carry required upstream notices and license decisions; blocked until complete.

## Tests, exact commands and honest results

Linux x86_64 environment (kernel `6.18.57`) inventory, 2026-11-11:
| Command | Result | Exit |
|---|---|---|
| `uname -srm` | `Linux 6.18.57 x86_64` | 0 |
| `command -v dotnet` | ABSENT | 1 |
| `command -v yosys` | ABSENT | 1 |
| `command -v nextpnr-ice40` | ABSENT | 1 |
| `command -v openroad`, `sta`, `opensta`, `openFPGALoader` | each ABSENT | 1 each |
| `dotnet --version` | `bash: dotnet: command not found` | 127 |
| `dotnet build`, `dotnet test`, fixture smoke, native tools | **NOT RUN** (missing prerequisite) | N/A |

**Observed PR CI after creating draft #55:** [EXT12 run 42910485367](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910485367) finished with `failure`; GitHub API returned no executed steps or retrievable job log for job `130159539735`. **CI is RED; tests remain NOT RUN/UNVERIFIED.** Other baseline workflows failed as well; no underlying cause is established from the available API. Do not infer a compiler/test failure or a successful test from this run.

Dedicated workflow `.github/workflows/ext-cw12-targets.yml` is scoped to this package and runs `dotnet restore tests/CircuitWeave.EXT12.Targets/CircuitWeave.EXT12.Targets.csproj`, `dotnet build ... -c Release --no-restore`, and `dotnet run --project ... -c Release --no-build` on a GitHub Ubuntu runner. It reports EDA **NOT RUN** even if an EDA executable happens to exist on the runner: availability is not approval. This project is a console assertion smoke (consistent with existing P11 tests), not a `dotnet test` test-adapter project; never count a no-tests-discovered `dotnet test` exit 0 as PASS.

Fixture coverage: valid FPGA/ASIC plans; newline-injected top/clock/version, null tool version, non-ASCII/path metacharacters, wrong Liberty name/corner, forged/stale plan fields and RTL identity; fixed argv/no flash; deterministic replay; unsupported part/PDK; clock absent/duplicate; malformed clock frequency/PCF/SDC injection; missing/malformed/stale Liberty; stale netlist/descriptor/report; invalid tool hash/path; missing timing, unconstrained endpoints, negative slack, incomplete timing, cancellation, and immutable plan exposure. All synthetic reports remain untrusted and cannot become `IsQualifiedPpa`.

### OS/native matrix

| Host | Data-only plan + synthetic checks | Native Yosys/nextpnr | Native STA/OpenROAD | Programming |
|---|---|---|---|---|
| Linux (.NET 11 runner) | Original #55 CI failed before observable test steps; follow-up CI pending | BLOCKED: approved pins/runner missing | BLOCKED: PDK/corner/pins/runner missing | PROHIBITED |
| Windows | source-compatible intent; not tested | UNSUPPORTED by current Linux ToolBridge policy | UNSUPPORTED | PROHIBITED |
| macOS | not tested | UNSUPPORTED | UNSUPPORTED | PROHIBITED |

## Blockers and follow-on ownership

1. Approved SHA-256 + version/absolute executable path for all binaries and recursively loaded dependencies are absent. ToolBridge native eligibility needs runtime-specific review.
2. No physical FPGA board/package pin qualification, empirical timing report or placement replay. Exact clock PCF syntax != timing closure.
3. No pinned PDK, Liberty process/voltage/temperature corner, parasitics, report parser and trustable OpenSTA/OpenROAD execution.
4. No independent G4–G8 evidence from this package; no general PPA, source↔RTL equivalence or ASIC sign-off.

This PR intentionally does not relax any earlier gate, write outside EXT12 allowlist or merge itself.

## Post-merge review, 2026-11-11 (EXT12 follow-up)

Reviewed merged PR [#55](https://github.com/yuriyyak23/CircuitWeave/pull/55), current main at audit start `dc638f025bcaf00ad0f2dfd5dfd0595ab6c0232a`. Affected files remain within the same EXT12 allowlist. Confirmed defects and remediations:

1. **High — command-plan field newline admission:** C# regular-expression `$` matches before a terminal newline. Top module, clock port and tool-version patterns permitted trailing newline despite their intended ASCII identifiers. Replaced with true whole-string anchors `\A...\z` and negative fixtures; this must remain safe even before a native runner exists.
2. **Medium — native executable path lexical validation:** the old absolute-path check permitted semicolons and other dangerous punctuation (and non-ASCII normalization ambiguity). Restrict paths to canonical segmented ASCII filename characters. This is still not a filesystem permission, symlink, ELF or hash verification.
3. **Medium — null version crash:** an externally built tool pin with `Version = null` could throw from `Regex.IsMatch` instead of a structured `CW-EXT12-TOOL-PIN` refusal. Now checks null explicitly. The public digest helper also rejects null fields with `ArgumentException`; provider-side `Plan` returns typed blocked diagnostics.
4. **Medium — unrelated Liberty accepted:** previously any `library (...)` substring was accepted, including a wrong library and PVT corner. The scoped mode now requires a balanced, named `sky130_fd_sc_hd__tt_025C_1v80` Liberty header. This is **not** a complete parser, corner authorization, PDK revision pin or ASIC sign-off.
5. **Medium — post-plan metadata tampering:** the original raw timing importer compared only a plan SHA-256 string supplied by the caller. Plans copied with changed part/clock/tool pins/argv could retain the same plan digest. Plans now include explicit FPGA RTL SHA-256 and a v2 fingerprint of all exposed target and tool metadata; importer rejects inconsistent plans. This remains **structural self-consistency only**, not authenticated tool provenance.

**Verification record:** `uname -srm` => `Linux 6.18.57 x86_64` exit 0. `command -v` for `dotnet`, `yosys`, `nextpnr-ice40`, `opensta`, `sta`, `openroad`, `openFPGALoader` => absent, exit 1 each. `dotnet --version` => command not found, exit 127. Therefore local `dotnet build`, `dotnet test` and the dedicated smoke remain **NOT RUN**, not PASS. Original post-merge PR CI [run 42911003210](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42911003210) reported `failure`; its job `130161323566` returned no step summaries and log retrieval failed (HTTP 404 BlobNotFound). Root cause is unconfirmed; the follow-up cannot claim this as successful compilation.

Native synthesis/P&R/STA, actual version/hash of executable + transitive dependencies, exact PDK materialization and independent timing closure are **BLOCKED**. FPGA programming remains **PROHIBITED**. No work outside the EXT12 allowlist is authorized and no other implementation/evidence module is changed.
