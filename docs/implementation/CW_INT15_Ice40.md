# CW-INT-15 — iCE40 HX8K CT256 acceptance-to-physical preflight

Status (2026-11-19): **partial, fail-closed Core implementation**; iCE40 native synthesis/P&R/STA **BLOCKED / NOT RUN**; no physical signoff. Base `CircuitWeave/master@555672232e46cb4e8b157e2d1b1db1e873c4194e` (plan PR #1 already merged). Package: [CW-INT-15](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md). Dependencies: CW-INT-08, CW-INT-12, CW-INT-14.

## Implemented owned slice (S8 input gate, no native execution)

`Ice40Hx8kTargetImplementationProvider` implements the existing `IExternalTargetImplementationProvider` and consumes a `HardwareCompilationResult` returned **by the existing Coordinator**, not a `HardwareCandidateResearchResult`. It refuses absent/unaccepted candidate, missing independent ladder Passed disposition, incomplete stage transitions or changed RTL bytes. It re-hashes exact UTF-8 SV bytes and requires equality to the `rtl` role supplied to EXT12, then uses the existing `HardwareCompilationCoordinator.ComputeRtlSetDigest`. This is structural checking of a handed-off object; a public record or asserted `Accepted=true` is **not independently authenticated** and cannot become native execution approval.

It requires the exact EXT12 `iCE40HX8K-CT256` descriptor, fixed Yosys/nextpnr *proposed* pins and one scalar SV file. It reads only an **expected, untrusted Yosys JSON** `modules[top].ports` with each scalar input/output having a numeric net bit, a named input clock, and a one-to-one PCF mapping of all ports. Missing, duplicate, extra, stale or vector port constraints are refused. The adapter does **not** prove that a pad name exists on the physical CT256 package or that a netlist is Yosys-generated: manufacturer/package pinout provenance and independent RTL↔mapped equivalence are separate mandatory gates.

The resulting `Ice40PreflightSnapshot` has a deterministic `cw.int15.filelist.v1` identity including fixed relative role paths and exact SHA-256/size for `inputs/design.sv`, `inputs/expected-synth.json`, `inputs/pins.pcf`; exact accepted RTL-set digest; `cw.int15.pcf-coverage.v1` digest. Inputs are frozen as data, no disk write. It contains **zero** raw area/timing/netlist/physical hashes and no tool invocation audit. The existing EXT12 data planner remains intact and the original `DescriptorOnlyTargetImplementationProvider` remains the fallback. No changes to HardwareBridge, Golden sources, Studio, P02 or P06.

## Result dispositions and trust boundaries

- Descriptor/RTL/PCF/netlist contract mismatch: `Blocked` and specific `CW-INT15-*` or EXT12 diagnostic, zero outputs.
- Structurally eligible snapshot: **`NotRun / CW-INT15-ISOLATION-NOT-APPROVED`** with frozen input identities only.
- `ExternalTargetReportImporter` continues treating any caller-supplied timing as at most `ReportOnly`; negative slack, unknown paths or substituted report bytes are `Blocked`.
- `IsQualifiedPpa` remains false in every case. No auto FPGA programming, no ASIC signoff, no false `Verified`.

A complete CW-INT-15 runner **cannot be enabled** by merely swapping this provider: the current `ExternalToolActionPlanner.ExecuteApprovedAsync` always refuses `CW-EXT01-ISOLATION`. Do not call `PinnedProcessToolBridge.InvokeAsync` directly or introduce a second executor. A production native follow-on must be separately reviewed after CW-INT-14 provides approved isolated launch + exact binary/library pins and workspace/race defenses. The follow-on must freeze filelist materialization with pre/post hashes, compare *actual* Yosys JSON to expected bytes, independently qualify mapped-netlist equivalence and board/pad assignment, run nextpnr HX8K CT256 with actual constrained STA and zero unknown paths, capture native stdout/stderr/argv/exit/audit, output file SHA-256, timing/area/asc/netlist artifacts, repeatability receipts, and publish via Core immutable publisher without promoting verification or physical signoff.

## Version, compatibility and migration

- No existing positional contract changed. `ExternalTargetImplementationObservation.Ice40Preflight` is optional and absent for all legacy providers. Existing EXT12 `cw.ext12.plan.v2` identities remain byte-compatible.
- New preflight identity tags: `cw.int15.filelist.v1`, `cw.int15.pcf-coverage.v1`. These are input descriptors, **not** externally attested signing/approval protocols.
- Existing consumers can continue using `DescriptorOnlyTargetImplementationProvider`. For an opt-in S8 preflight, pass only a coordinator-produced promoted `HardwareCompilationResult` into `Ice40Hx8kTargetImplementationProvider`; a candidate-only result cannot be passed. Do not use a synthetic result outside unit tests. No DI autowiring, launcher, plugin, or native target provider is registered.
- This slice deliberately rejects multiple SV files, buses/vector PCF and complex Yosys port shapes. No claim of supporting full CPU top. No native pinout whitelist or physical clock-source proof is available.

## Evidence and open gates

Local environment (current task): `git ls-remote https://github.com/yuriyyak23/CircuitWeave.git HEAD` failed because the container cannot resolve github.com; repository reads and writes used the connected GitHub API. `command -v dotnet`, `command -v yosys`, `command -v nextpnr-ice40` absent. Thus **local .NET build/test: NotRun; native Yosys/nextpnr: NotRun**. This is neither a passing tool test nor any physical observation. CI workflow `.github/workflows/cw-int15-ice40-preflight.yml` runs a real .NET 11 assertion console on a GitHub runner (when available), only for *preflight* fixtures; it does **not** run native tools or make equivalence claims.

Mandatory remaining gates: verified CW-INT-08 real emitted RTL; CW-INT-12 authority-backed promotion receipts and frozen producer workspace; CW-INT-14 isolated audited action driver; vendor-qualified CT256 pad/board contract, exact pinned Yosys+nextpnr binary and transitive library SHA/version, independently checked mapped-netlist identity, full native timing/area artifacts including failing/unconstrained paths, repeatability on supported Linux host, and immutable physical publication through Core publisher. Windows/macOS native execution unsupported by current ToolBridge policy. All downstream physical release/ASIC/CPU signoff stays **Blocked**.
