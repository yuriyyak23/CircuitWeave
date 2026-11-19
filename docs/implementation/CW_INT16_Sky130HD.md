# CW-INT-16 — Sky130HD pinned data preflight and physical receipt refusal

**Status (2026-11-19): PARTIAL / native flow BLOCKED / ASIC signoff BLOCKED.**
This is a Core-owned incremental review slice of [CW-INT-16](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md), not an implemented Sky130HD physical flow. Based on \`CircuitWeave/master@555672232e46cb4e8b157e2d1b1db1e873c4194e\` (planning PR [#1](https://github.com/yuriyyak23/CircuitWeave/pull/1) merged). Required upstream CW-INT-13, -14, -15 have no confirmed merged implementation in this baseline. P16 still reports incomplete CPU. No Golden C# files or HybridCPU-Compilers files are modified.

## Existing-owner integration and contract versions

- Reuses \`ExternalTargetImplementationRequest\`, \`ExternalTargetDescriptorAdapter.Plan\`, \`DescriptorOnlyTargetImplementationProvider\`, \`ExternalTargetReportImporter\` and the existing \`ExternalTargetImplementationObservation\` SPI. No second native executor, registry, compiler, signing service or verification ladder is added.
- Preserves EXT12 \`cw.ext12.descriptor.v1\` and \`cw.ext12.plan.v2\` and the original positional constructors. The added opt-in \`ExternalTargetImplementationRequest.Sky130HdProfile\` is null for all old consumers. Existing iCE40 and read-only Sky130HD modes therefore keep their previous behavior.
- New purely **data-only** \`cw.int16.sky130hd.profile.v1\` binds a prior EXT12 nominal TT gate-netlist/SDC/Liberty plan, upstream *claimed* accepted RTL identity/receipt digests, a full same-release set of byte-pinned collateral, and named native tool proposals. Neither an upstream receipt *string* nor a hash is reinterpreted as independently accepted RTL.
- \`Sky130HdPhysicalPreflight.Plan\` returns \`AcceptedAsData\` and an unkeyed deterministic SHA-256 fingerprint; \`NativeExecutionApproved=false\` and \`IsPhysicalSignoff=false\` permanently. An invalid profile returns \`Blocked\` via the **existing** provider; a valid profile returns \`NotRun / CW-INT16-ISOLATION-NOT-APPROVED\`.
- \`ExternalTargetReportImporter.InspectSky130Hd\` cross-checks bounded raw report bytes, digests, declared metrics and a fixed post-processor text grammar. Even fully consistent, **untrusted synthetic** reports remain \`ReportOnly / CW-INT16-REPORT-UNATTESTED\`; separate \`Sky130HdSignoffDisposition\` is \`Blocked / CW-INT16-INDEPENDENT-SIGNOFF-MISSING\`. No \`Verified\`, tapeout-ready or Golden equivalence flag is available.
- Contract migration: existing requests without \`Sky130HdProfile\` are unchanged. To opt in, populate that property on an EXT12 Sky130HD request. Do not replace EXT12's nominal read-only mode or route FPGA iCE40 observations through the ASIC profile. In future, the approved owner must re-resolve the independent accepted-RTL receipt rather than trust the submitted SHA-256 string.

## Profile roles and limitations

The sole supported declared PVT is \`sky130_fd_sc_hd__tt_025C_1v80\`, \`tt_025C_1v80\`, 1.80 V, 25°C. **This nominal single-corner profile is not signoff corner coverage.** Unsupported PDK/corner/voltage/temperature is \`Blocked\`; SS, FF, variation, RC extraction calibration and tapeout releases are not implemented.

Mandatory in-memory pinned byte roles: \`cells-lef\`, \`cells-spice\`, \`drc-deck\`, \`liberty\`, \`lvs-deck\`, \`pdk-license\`, \`rc-corner\`, \`tech-lef\`. Limits: 8 MiB per role, 32 MiB aggregate; no caller-supplied filesystem path is executed, loaded, or followed. Each role has a declared 40-character PDK Git revision, SPDX identifier, nominal corner and exact byte digest; release/license/Liberty pins must agree across roles and with EXT12. These declarations **do not prove** actual release provenance, legal license compatibility, LEF/Liberty/RC content consistency, transistor models or DRC/LVS deck qualification. A native-capable increment must independently obtain and validate upstream licenses/notices and the full PDK dependency closure, not rely on fixture strings.

Proposed native tools: \`yosys\`, \`openroad\`, \`opensta\`, \`magic\`, \`netgen\`, each with explicit version, absolute lexical executable path and SHA-256. OpenROAD/OpenSTA proposals must exactly match EXT12. Missing or malformed pins are rejected, but valid syntax **does not imply an installed, root-owned, safe, licensed or approved binary**. Real Linux path/symlink enforcement belongs to the sole \`PinnedProcessToolBridge\` under an approved isolation policy.

A conservative lexical check rejects gate netlist instances using \`sky130_fd_sc_hd__*\` cells absent from either the named Liberty cells or LEF macros, or netlists without a recognizable library cell. This is a **negative filter only**: it is not a Verilog/LEF/Liberty parser, voltage-domain validation, mapped netlist equivalence or technology signoff.

The existing EXT12 SDC grammar is restricted to one \`create_clock\` statement. It cannot establish input/output constraints, generated clocks, all paths, exceptions or multi-corner completeness. It therefore cannot support physical signoff without a separately reviewed typed constraints profile and independent STA endpoint audit.

## Expected physical evidence and what is actually checked

A future approved runner must retain **all** intermediate files in its own protected workspace and produce: synthesized gate netlist, floorplan/placed/CTS/routed DEF, extracted SPEF, setup and hold STA raw reports, DRC, LVS, area, power and ToolBridge audit, tied to the accepted RTL and PDK input closure. \`InspectSky130Hd\` requires corresponding role names: \`synth-netlist\`, \`floorplan-def\`, \`placed-def\`, \`cts-def\`, \`routed-def\`, \`extracted-spef\`, \`sta-setup\`, \`sta-hold\`, \`drc\`, \`lvs\`, \`area\`, \`power\`, \`tool-audit\`.

The narrow deterministic report-normalization grammar (one key per line) is:

\`\`\`text
worst slack: 0.42
Unconstrained endpoints: 0
Total DRC errors: 0
Total LVS mismatches: 0
Area um2: 1200.5
Power mW: 0.2
\`\`\`

Setup and hold are separate, each with its own \`worst slack\` and unconstrained count. Strictly reject missing/duplicate labels, WNS disagreement with accompanying scalar claims, negative slack, nonzero unconstrained endpoints, DRC/LVS discrepancies, bad/missing parasitics/DEF, missing/changed raw bytes, nonpositive area or negative power. The grammar is a **future post-processor interface**, not OpenSTA/Magic/Netgen's native raw output syntax. A reviewed native parser and independent file-descriptor/output receipt are still needed. A fresh SHA-256 computed by an adversary can replace both bytes and claimed hash: this gate deliberately refuses to call that independently authenticated.

\`ExternalTargetImplementationObservation.TimingReportDigest\` currently identifies the setup report only; \`PhysicalDatabaseDigest\` identifies routed DEF, \`AreaReportDigest\` the area report, and \`PlacedNetlistDigest\` stays null because DEF is **not** a gate netlist. Raw report role hashes do not certify power, PPA closure, DRC/LVS pass, target authenticity, or tapeout approval.

## Missing gates: do not promote

| Seam/gate | Current state | Production requirement |
|---|---|---|
| S6 Accepted RTL input | **Blocked** | P06/P02 scope-qualified RTL acceptance with independently rederived receipt and source closure; P16 CPU is incomplete |
| S7 Native safety | **Blocked** | CW-INT-14 approved OS-specific isolated execution using the *existing* ToolBridge: full native executable/dependency closure, cancellation/timeout/process-tree, symlink/TOCTOU and workspace policy |
| S8 Synthesis and P&R | **NotRun** | CW-INT-15 and native-capable ASIC-specific Yosys/OpenROAD synth, floorplan, place, CTS, route and extract, with actual recorded exit/audit/hashes |
| ASIC collateral qualification | **Blocked** | Approved Sky130HD PDK release/revisions, license/notices, liberty/LEF/tech LEF/RC, GDS/SPICE, DRC/LVS decks, corner mapping and matched tool dependency pins |
| ASIC timing | **NotRun** | Independent OpenSTA setup/hold including extracted parasitics, all unconstrained endpoints, generated clocks, I/O constraints, SS/TT/FF and required RC/PVT corners |
| ASIC signoff | **Blocked** | Separately authorized PDK-specific independent physical review of DRC/LVS/STA, area/power limits, yield assumptions and immutable provenance |
| S9 Publication | **Blocked** | Scoped immutable physical artifact receipts via the existing publication owner, not direct adoption of caller-provided hashes |

No automated native scripts, \`Process.Start\`, \`PATH\` resolution, PDK downloads, fake proof receipts or unapproved EDA workflows have been introduced in CW-INT-16. The static format does not allow \`reporting success\` from a missing tool, zero exit code, a raw digest, a Studio snapshot, or a synthetic passing report.

## Verification / reproduction

Dedicated console assertion project (not a \`dotnet test\`-adapter assembly):

\`\`\`bash
dotnet restore tests/CircuitWeave.CWINT16.Sky130Hd/CircuitWeave.CWINT16.Sky130Hd.csproj
dotnet build tests/CircuitWeave.CWINT16.Sky130Hd/CircuitWeave.CWINT16.Sky130Hd.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT16.Sky130Hd/CircuitWeave.CWINT16.Sky130Hd.csproj -c Release --no-build
\`\`\`

The test project exercises deterministic profile replay; wrong TT vs SS and 1.8V vs 1.6V; mixed PDK revision, corrupt tech LEF, wrong LEF cell, wrong Liberty, mismatched license; absent/malformed/mismatched tool pins; stale SDC; FPGA/ASIC separation; cancellation; WNS mismatch, unconstrained endpoints, DRC/LVS failure, stale/missing SPEF and changed routed DEF; caller mutation; \`ReportOnly\` vs separate \`Blocked\` signoff; source fixture hashing; old EXT12 request behavior. **All files in the test are explicitly synthetic** and cannot establish real tool, PDK or physical functionality.

CI: \`.github/workflows/cw-int-16-sky130hd.yml\` runs the console project on an Ubuntu .NET 11 runner, captures the stdout SHA-256 and inventories native executables without launching them. It does not use the \`dotnet test\` command to claim zero-discovered-tests PASS. Native/sandbox smoke is out of scope until CW-INT-14.

Observed *authoring container* prerequisites (not remote CI): \`command -v dotnet\`, \`yosys\`, \`openroad\`, \`opensta\`, \`magic\`, \`netgen\` all returned exit **1**; the host cannot build or run these tests or perform real EDA here. GitHub checkout is not available via host DNS; Core changes were committed with the authorized GitHub connector. This is **NotRun**, not build success. CI status and exact exit codes must be inspected after PR creation.

Golden source directory was never mounted, opened for writes, or modified by this package. This provides a scope-level no-write guarantee, **not** a claimed before/after SHA comparison of the actual Golden repository. Such a comparison remains required for a future native-enabled integration test.

**Native execution, independent accepted RTL, multi-corner signoff, DRC/LVS and tapeout are explicitly NOT completed by this PR.**
