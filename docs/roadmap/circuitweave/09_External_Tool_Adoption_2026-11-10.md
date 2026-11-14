# External tools first — CircuitWeave provider adoption roadmap (2026-11-10)

**Status:** decision proposal / DOCS ONLY; no executable/tool/RTL qualification performed by this PR.
**Base reviewed:** CircuitWeave `main` `a7b031f0f4525da898b9df640944574e870ab332`; counterpart Studio `310bc7f2426fd661fd6866c32d6687ceb9a476dd`.
**Scope:** independent CircuitWeave platform for third-party hardware projects. HybridCPU-specific migration is **not** a prerequisite. This is an additive overlay to [P0–P10](01_Milestones.md), [G0–G8](08_Audit_Implementation_Gates.md), the [P15](P15_Traceability.md) source-anchored audit, and [Studio producer gates](10_Studio_Integration.md); it does NOT change status or claim parity with the missing original normative Whitebook archive.

## Product decision: own semantics, adopt engines

| Area | Current source evidence (main) | Decision | Do not duplicate |
|---|---|---|---|
| Hardware Attributes / Bindings | `src/CircuitWeave.Contracts/HardwareAttributes.cs`; `src/CircuitWeave.Bindings/Resolvers.cs`; local v0.2/v0.3 codecs | **OWN/CONTINUE** exact source/contract/status, canonical lock and independent verifier authority | Never replace fail-closed binding with name-based matching from a package manager |
| C# hardware import + HwComponent | `src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs`; `src/CircuitWeave.Components/HwComponent.cs` | **OWN/CONTINUE** typed Roslyn admission, immutable structural elaboration | Do not import arbitrary C# via third-party HLS without separate proof |
| Portable HWIR | `src/CircuitWeave.HWIR/CanonicalHwirCodec.cs`; `BoundedHwirSemanticValidator.cs` | **OWN/CONTINUE** portable semantics, canonical serializer and validator | Never substitute Yosys JSON, SystemVerilog AST, ROHD AST or CIRCT dialect as public HWIR contract |
| CIRCT backend | `src/CircuitWeave.Backend.Circt/CirctScalarCandidateEmitter.cs`, `CirctBackend.cs` | **OWN ADAPTER** to externally pinned CIRCT CLI | No new local SystemVerilog optimizer, parser or MLIR clone |
| Verification | `src/CircuitWeave.Verification/IndependentLadder/IndependentVerificationRunner.cs`; `Formal/BoundedCombinationalFormalVerifier.cs` | **OWN EVIDENCE AUTHORITY + PROTOCOL ADAPTERS**; add Verilator/cocotb/SBY/EQY/MCY where evidence scope fits | No in-house universal SAT/SMT, RTL simulator, formal solver, mutation engine |
| IP | `src/CircuitWeave.IP/LocalIpQualification.cs` and `Providers.cs` | **OWN COMPATIBILITY/LOCK**, adopt FuseSoC/IP-XACT/PULP/PeakRDL catalogs via offline import | No hand-written FIFO/CDC/AXI/CSR generators when independently qualified IP exists |
| Process execution | `src/CircuitWeave.ToolBridge/PinnedProcessToolBridge.cs` | **OWN POLICY**; bounded, exact hash/version/arguments, no shell and no implicit PATH | No free-form Python/shell/script execution from manifests |
| Optimization and passes | `src/CircuitWeave.Orchestration/PassExecution/*` | **KEEP deterministic planner/validator/cache**; evaluate CIRCT/Yosys/ABC for broad RTL optimization | No locally maintained synthesis/P&R/Boolean engine |
| Studio publication | `src/CircuitWeave.Visualization.Publishing/*` | **OWN immutable producer/evidence boundary** | No duplicate viewer, SVG canvas, waveform backend in compiler |

### Immediate implications

- The bounded local Yosys SAT checker is **already present**. SBY is an *additional* property orchestration provider, EQY is scoped to *RTL ↔ RTL*, MCY supplies mutation coverage. None of them alone proves original C# ↔ RTL.
- FuseSoC/IP-XACT/PULP/OpenTitan/PeakRDL provider classes in `src/CircuitWeave.IP/Providers.cs` currently refuse when unqualified. Build those adapters through the strict local `cwip.local/v1` qualification path; do NOT replace it with discovery-success=verified.
- ToolBridge's Linux executable rules currently assume trusted root-owned binaries. Do not relabel this as a Windows process sandbox. Scoped Windows/native launch is owned by Studio for its UI providers; a cross-platform compiler runner requires separate design/review.

## Adoption decisions / ready-to-evaluate tools

`ADOPT` below means **schedule a proof of concept (PoC)**, not automatic runtime installation or accepted RTL. All versions, executable digests, licenses and formats must be resolved by the implementing PR.

| ID | Stage | External tools / source | Adapter input → output | Decision | Gate |
|---|---|---|---|---|---|
| EXT-C00 | P0 | existing .NET 11 SDK, `CircuitWeave.slnx`, CI | baseline test reports | **FIX FIRST** | main CI green and explicit skipped-tool reporting |
| EXT-C01 | P0 | [CIRCT](https://circt.llvm.org/) | admitted HWIR → MLIR hw/comb/seq → candidate SV | **ADAPTER** existing emitter/bridge | exact native tool pins; malformed/unsupported fail closed; SV lint/sim |
| EXT-C02 | P0 | [Verilator](https://github.com/verilator/verilator) + [cocotb](https://github.com/cocotb/cocotb) | SV + vectors → simulator outputs, traces, coverage | **ADOPT** independently driven oracle | injected wrong output and reset detected; no simulator exit=0 as proof |
| EXT-C03 | P0 | [Yosys](https://github.com/YosysHQ/yosys) + [SBY](https://github.com/YosysHQ/sby) + [EQY](https://github.com/YosysHQ/eqy) + [MCY](https://github.com/YosysHQ/mcy) | canonical properties/RTL pair/mutation suite → raw status/witness/coverage | **ADOPT; keep current Yosys SAT** | SAT+UNSAT+unknown/timeouts; independent witness; domain/scope/assumptions linked |
| EXT-C04 | P0 | [slang](https://github.com/MikePopoloski/slang) | HDL filelist/top/defines → diagnostics + typed/AST metadata | **ADOPT** for external SV import analysis | no wholesale import of arbitrary SV into HWIR; source locations stable |
| EXT-C05 | P1 | [Verible](https://github.com/chipsalliance/verible) | SV → lint + format reports | **ADOPT** as advisory formatting/lint | never replace CIRCT/HDL semantic qualification |
| EXT-C06 | P1 | [FuseSoC](https://github.com/olofk/fusesoc) + [Edalize](https://github.com/olofk/edalize) | pinned core/filesets/target → deterministic planned EDA flow | **ADOPT in isolated runner** | generated commands audited, all child binaries/inputs pinned; no arbitrary scripts from manifests |
| EXT-C07 | P1 | [Bender](https://github.com/pulp-platform/bender) | Bender.yml/lock → ordered filesets + exact dependency graph | **OPTIONAL alternative** to FuseSoC; not a second authority | pinned immutable dependency closure verified independently |
| EXT-C08 | P1 | [SystemRDL / PeakRDL](https://github.com/SystemRDL/PeakRDL), [RgGen](https://github.com/rggen/rggen) | approved register specification → candidate CSR SV/C headers/docs | **ADOPT** adapter, not CSR parser clone | read/write, access, reset, endian/byte enables checked against typed contract |
| EXT-C09 | P1 | [PULP Common Cells](https://github.com/pulp-platform/common_cells), [PULP AXI](https://github.com/pulp-platform/axi), [OpenTitan](https://github.com/lowRISC/opentitan) | exact IP revision + source/license → qualified IP binding | **ADOPT** as source of reusable RTL | reset/CDC/latency/handshake/collision/evidence; commercial license review |
| EXT-C10 | P2 | [nextpnr](https://github.com/YosysHQ/nextpnr), vendor tools, [OpenROAD](https://github.com/The-OpenROAD-Project/OpenROAD), [OpenSTA](https://github.com/The-OpenROAD-Project/OpenSTA) | named target + gate netlist/constraints → PPA/STA reports | **ADOPT** for supported targets | exact device/library/constraints/version, NO universal PPA claim |
| EXT-C11 | Research | [ROHD](https://github.com/intel/rohd), [SharpHDL](https://gitlab.com/SharpHDL/SharpHDL), [SME](https://github.com/kenkendk/sme), [Quokka](https://www.nuget.org/packages/Quokka.FPGA/) | separately authored design → HDL / test fixture | **EXPERIMENTAL INTEROP only** | alternate frontend outputs cannot bypass Roslyn/HWIR/verification; license/semantic ABI investigation |

### Parallel Studio work: do not implement in this repository

[Studio-specific adoption plan](https://github.com/yuriyyak23/CircuitWeave-Studio/blob/main/docs/roadmap/External_Tools_Adoption_2026-11-10.md) owns:
- `slang-server` → HDL navigation and diagnostics; this compiler may export read-only source maps and artifact identities, **not** editor source-navigation UI.
- Yosys `write_json` → ROHD Schematic Viewer/netlistsvg. The compiler owns a candidate Yosys JSON artifact only if the producer runs it; not a schematic renderer.
- `wellen`/WaveCrux/ROHD Wave Viewer/Surfer → large waveforms, FST/GHW, cursor and cross-probing. Compiler supplies real VCD/FST and scoped evidence, no viewer implementation.
- SBY/EQY/MCY results → Studio Evidence Explorer. **Studio displays independent authority outputs; it cannot award VerifiedEvidence based on a JSON status string.**

## Safe provider integration: required contract

Each integration PR declares:
1. **Capability + owner:** exact tool and invocation API/format; `capabilityId` and provider version, chosen target/OS, no unspecified shell fallback.
2. **Supply chain:** pinned executable AND dependencies; content digest; provenance, SBOM/license decision with redistribution/no-redistribution recorded.
3. **Execution isolation:** explicit trust level (data-only/native trusted/external script-engine); no implicit PATH, network, plugins or executing instructions from a project file; budgets for argv/stdout/stderr/files/CPU/memory/time; kill process tree and cancel; TOCTOU limitations documented.
4. **Immutable inputs/outputs:** source filelist, module/top, defines, clock/reset, target and assumptions; per-file hash of outputs, command transcript, exact exit state; unknown/truncated/timeout remains blocked.
5. **Evidence mapping:** functional equivalence and simulator runs remain independent from compiler's claimed success; SBY/EQY/MCY report scope and property coverage, not universal Golden C# proof.
6. **Negative/mutation tests:** wrong pin/unknown version/tool, bad HDL, wrong bus width/latency, injected RTL error, missing witness, stale generated outputs, malformed reports, untrusted path, unsupported target/OS.
7. **Comparison against in-house functionality:** supported formats, performance at realistic size, maintenance/license cost, fallback and removal plan before freezing work.

### Special stop condition: FuseSoC/Edalize and scripts

Edalize/FuseSoC are Python orchestration tools that can configure/build/run **other processes**. The existing `PinnedProcessToolBridge` does not safely authorize an opaque nested Python build. Until a reviewed isolated runner (separate container/VM, explicit mount/network/identity restrictions and child process accountability) exists:
- allow data-only/offline `core/EDAM` discovery or configuration in a trusted environment;
- prohibit running generated shell scripts, arbitrary build hooks or dependency downloads from user-controlled workspaces;
- do not treat `FuseSoC run` or `Edalize.run` as a directly approved tool invocation;
- keep Source→lock→HWIR→RTL→evidence integrity as CircuitWeave-owned boundaries.

## Work packages / order of execution

| Work package | Priority | Dependencies | Definition of Done |
|---|---|---|---|
| EXT-00 Baseline, inventory and decision freeze | P0 | none | green required CI; repo source paths / existing provider SPI / installed tool version inventory; original v0.2 normative parity remains honest |
| EXT-01 Shared immutable tool/artifact registry | P0 | EXT-00 | consolidate existing `IHardwareToolBridge`, `IHardwareIpProvider` and evidence models *without new competing registries*; schema/supply-chain matrix |
| EXT-02 CIRCT + Verilator/cocotb vertical slice | P0 | EXT-01 | real independent scalar candidate RTL + trace/digest and negative mutation, candidate-only until accepted |
| EXT-03 Formal/MCY integration | P0/P1 | EXT-02 | SBY/EQY/MCY scoped reports, SAT/UNSAT/witness and mutation checks; no self-attestation |
| EXT-04 slang + optional Verible | P1 | EXT-01 | read-only diagnostics, source identity, rejects unsupported AST projections |
| EXT-05 IP catalog + CSR | P1 | EXT-01, EXT-03 | local FuseSoC/Bender dependency import, PeakRDL CSR, PULP FIFO/AXI with temporal/license/pin evidence |
| EXT-06 Sandboxed EDA orchestration | P1/P2 | EXT-01, threat-model approval | reviewed execution model for Python/child processes + deterministic build replay |
| EXT-07 FPGA/ASIC target providers | P2 | EXT-02, EXT-05, EXT-06 | target-specific synth/P&R/STA, no PPA from default generic settings |
| EXT-08 Cross-repo producer/consumer matrix | P0/P1 | EXT-02 and Studio roadmap | latest main-to-main schema tests; candidate/verified trust monotonicity |

## Minimum first demonstration

A clean third-party (non-HybridCPU) scalar component: source + manifest + HwComponent → validated canonical HWIR → CIRCT SystemVerilog → Verilator/cocotb golden vectors → Yosys/SBY property check → immutable evidence → optional Yosys JSON/waveform publication. Inject wrong-sign-extension / changed latency / stale hash to require refusal. Studio must open output without claiming full qualification from syntax or files alone.

## References and limitations

- Repo: [P11 local IP qualification](../../implementation/P11_IP_Provider_Qualification.md), [P07 formal adapter](../../implementation/P07_BOUNDED_FORMAL.md), [ToolBridge hardening](../../implementation/P10_ToolBridge_Security.md).
- Official projects: [slang](https://github.com/MikePopoloski/slang), [Verible](https://github.com/chipsalliance/verible), [SBY/EQY/MCY](https://yosyshq.readthedocs.io/en/latest/tools.html), [Edalize](https://github.com/olofk/edalize), [FuseSoC](https://github.com/olofk/fusesoc), [Bender](https://github.com/pulp-platform/bender), [PeakRDL](https://github.com/SystemRDL/PeakRDL), [PULP Common Cells](https://github.com/pulp-platform/common_cells), [PULP AXI](https://github.com/pulp-platform/axi).
- **Nothing in this document proves the external tools are installed, qualifiable or commercially redistributable.** Hardware IP licenses differ from executable licenses; review each dependency/version and generated output. The docs-only PR does not upgrade any existing roadmap gate status.
