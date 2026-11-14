# P12 — HybridCPU migration contracts (inventory only)

**Scope:** CircuitWeave only, contract descriptors and fail-closed entrypoints. **Not** a
Golden CPU import, CPU simulation, sequential RTL implementation, SRAM inference,
hardware synthesis, or independent equivalence evidence.

**Original implementation baseline:** `main` at `4119439cbab0836d0452a81becd530c663b81887`.
**Post-merge audit baseline:** `main` at `85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e` (2026-11-10). The frozen external Golden commit is
`6946ccab9d888f7dae0a4d8e18480f436138acd9` (read-only). Existing sample
`samples/HybridCPU/bindings.v0.2.json` contains a proposed scalar AddWord binding
and blocked scheduler/SRF examples. Its `core_clk` and `core_reset` are nominal
identities; they do **not** establish clock edges, reset polarity/kind/priority, stalls,
collisions, or Golden cycle semantics.

## Architectural interface, not hardware

- `hybridcpu.arch.typed-lanes.v1`: exactly **4 SMT contexts**, **8 typed VLIW lanes**;
  lanes 0–3 scalar ALU, 4–5 LSU, lane 6 shared **DMA/MatrixTile, HardPinned**,
  lane 7 branch/system. Each lane has a stable `hybridcpu.lane.N.v1` ID.
- `hybridcpu.effect.{pc,retire,memory,trap}.v1`: required PC, retire,
  memory, trap observability. `ValidateRetireTrace` checks **caller-supplied metadata**
  for strictly increasing global and per-context ordering and conditional
  memory/trap effects. A retired lane 4/5 LSU operation must be declared memory
  and have a memory effect; self-relabeling as non-memory cannot bypass it.
  Empty traces and windows exceeding `MaxRetireObservations = 8192` emit
  stable diagnostics. This does **not** independently establish authenticity,
  completeness, functional correctness, or CPU cycle/retire equivalence.
- `hybridcpu.schedule.software-vliw.v1` is **distinct** from
  `hybridcpu.schedule.rtl-cycle.v1`. Nomination is not an RTL cycle schedule.
  `HybridCpuContractIds.Lane` and `Effect` refuse out-of-domain values
  with `CW-P12-ARCH-007` rather than minting plausible fabricated IDs.
- In the frozen Golden `MicroOpScheduler.cs`, `NUM_PORTS = 16` describes
  **inter-core nomination ports** and `SMT_WAYS = 4` describes intra-core
  SMT nomination; these are *not* 8 VLIW execution lanes and cannot directly
  determine a packed RTL nomination layout. Packed fields, timing and arbitration
  remain blocked.

## Stateful inventory, all BLOCKED

| Component contract ID | Required unqualified facts | Source-side storage | Integration gate |
|---|---|---|---|
| `hybridcpu.scheduler.global-cycle.v1` | clock edge; reset polarity/kind/priority; stall behavior; state transition | no automatic hardware representation | INT-07 → INT-08 |
| `hybridcpu.scheduler.nomination.v1` | edge; reset; stall; SMT arbitration; packed nomination fields and valid/ready handshake; trap replay | `MicroOp?[]` (software array) | INT-08 |
| `hybridcpu.memory.srf.v1` | edge; reset; stall; storage/port geometry; read latency; read-during-write; read/write collisions | `RegisterEntry[]`, `byte[]` (software arrays) | INT-09 |

`HybridCpuStateInventory.Evaluate` always produces a complete, stable refusal
inventory for these unqualified adapters. Invalid clock/reset identity, implicit RAM,
software-scheduler-as-hardware, unknown ID, or fabricated nominal-only outputs
produce explicit **Refused** status. Nominal requests produce **Blocked** status.
Neither outcome can produce HWIR/RTL or imply a qualified implementation.
`GlobalCycleCounterAdaptedComponent.Describe`,
`MicroOpSchedulerAdaptedComponent.Describe`,
`StreamRegisterFileAdaptedComponent.Describe` and
`HybridCpuTop.Describe` throw `HybridCpuContractException` with a stable code.
The ScalarAddWord imported component remains an unverified import path;
the existing Golden and independent proof boundary are unchanged.

## Requirement → implementation → test → acceptance

| Requirement | Method / descriptor | Positive test | Negative / mutation test | P12 gate |
|---|---|---|---|---|
| 4 SMT, 8 typed slots and 4 ALU/2 LSU | `HybridCpuArchitecture.Inventory`, `Validate` | exact counts, kinds and stable IDs | wrong SMT, wrong width | GO for immutable inventory only |
| Lane6 DMA/MatrixTile hard pin; lane7 branch/system | `HybridCpuArchitecture.Validate` | exact roles and pin | lane6 remapped, unpinned | GO for rejection |
| PC/retire/memory/trap boundary | `HybridCpuArchitecture.Validate` | exact four effect IDs | missing memory effect | GO for contract presence, NOT proof |
| Per-context retire order and architectural effects | `ValidateRetireTrace` | interleaved observations covering 4 SMT contexts; bounded window at 8192 | empty/infinite trace, global/context reorder, wrong context, hidden LSU memory classification/effect, missing DMA memory/trap | GO for metadata checks; NO-GO for CPU traces |
| VLIW vs RTL schedule separation | `Validate`, `Evaluate` | distinct scheduling IDs | domain conflation | GO for refusal |
| Counter clock/reset/stall transition | `HybridCpuStateInventory.Contracts`, `Evaluate` | required facts explicitly null and Blocked | unsupported clock/reset | NO-GO sequential counter |
| Scheduler packed nomination, arbitration | `Evaluate`, `MicroOpSchedulerAdaptedComponent.Describe` | software array and blocked facts | fake-only outputs, inferred RAM, wrong schedule, blocked exception | NO-GO scheduler |
| SRF geometry, RDW and collisions | `Evaluate`, `StreamRegisterFileAdaptedComponent.Describe` | declared unqualified port/memory facts | inferred byte-array RAM; blocked exception | NO-GO SRF/RAM |
| Full CPU structural elaboration | `HybridCpuTop.Describe` | stable CPU-top ID | typed blocked exception | NO-GO CPU |
| Stable refusal behavior | `Validate`, `ValidateRetireTrace`, `Evaluate` | serial deterministic 128 replays | seeded descriptor/trace/request mutations | GO for deterministic diagnostics, NOT equivalence |

## Stable diagnostics

| Code | Meaning |
|---|---|
| `CW-P12-ARCH-001..006` | SMT, lane width, lane identity, pin, effect, scheduler boundary |
| `CW-P12-ARCH-007` | invalid lane or effect ID generation refused |
| `CW-P12-RETIRE-001..003` | ordering, context/lane bounds, effect observability |
| `CW-P12-RETIRE-004` | empty retire metadata cannot qualify behavior |
| `CW-P12-RETIRE-005` | observation budget exhausted; split input into bounded windows |
| `CW-P12-STATE-001..003` | unknown state, nominal-only fake, no sequential implementation |
| `CW-P12-CLOCK-001` | unsupported nominal clock/reset identity |
| `CW-P12-MEM-001` | implicit RAM inference forbidden |
| `CW-P12-SCHED-001` | software/hardware scheduler conflation |
| `CW-P12-TIME-001` | missing temporal evidence |
| `CW-P12-CPU-001` | CPU top deliberately blocked |

All IDs and diagnostics are deterministic, but an ID is never a proof digest.
Full future qualification requires exact source closure, portable graph validation,
target/tool lock and independent sequential cycle/retire/memory trace authority.

## Reproducible execution (NOT evidence of hardware)

```bash
dotnet --info
dotnet restore tests/CircuitWeave.P12.HybridCpu.Contracts/CircuitWeave.P12.HybridCpu.Contracts.csproj
dotnet build tests/CircuitWeave.P12.HybridCpu.Contracts/CircuitWeave.P12.HybridCpu.Contracts.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P12.HybridCpu.Contracts/CircuitWeave.P12.HybridCpu.Contracts.csproj -c Release --no-build
git diff --name-only origin/main...HEAD
```

**Local execution log:** `dotnet --info` / `dotnet restore/build/run/test` —
NOT RUN locally (SDK not installed in executor). A console smoke executable,
not an xUnit runner, is used: no false claim of `dotnet test` coverage.
Original P12 PR #19 checks were green: dedicated [P12 contract smoke run
#42748684998](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42748684998)
and shared [full solution run
#42748684997](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42748684997)
with SDK `11.0.100-rc.2.26504.105`. Post-merge audit fixes are validated by
the new PR's independent CI checks (see PR for actual result). Real CIRCT,
Verilator/Icarus, formal, and independent CPU cycle/retire comparison are
**NOT RUN** and do not form any P12 evidence.

## Integration required — strictly after independent merges

INT-07 clocked counter requires P03+P04+P17+P00+P06. INT-08 scheduler
requires INT-07+P12, including actual packed nomination ABI and Golden timing
oracle. INT-09 SRF requires P01+P03+P04+P06+P12, exact memory semantics and
adversarial read/write collision tests. INT-10 scalar CPU slice requires
INT-08+INT-09+P12. INT-11 adds SMT/VLIW/LSU/DMA/MatrixTile with P11 IP
provider locks. These are **serial** follow-on PRs. No changes to the owned
files of those pools, Whitebook, roadmap, `CircuitWeave.slnx`, Golden ISE or
CircuitWeave-Studio.

**GO:** truthful immutable CPU migration interface inventory and guarded
refusals, subject to P12 CI. **NO-GO:** scheduler/SRF/counter/CPU sequential
RTL, independently verified CPU, RAM synthesis, FPGA/ASIC target readiness.
