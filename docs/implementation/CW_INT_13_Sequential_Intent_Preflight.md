# CW-INT-13 — sequential intent preflight (bounded Core slice)

**Status:** partial implementation, structural-only / **Blocked** for production RTL, not a CPU implementation.  
**Base:** CircuitWeave `master@555672232e46cb4e8b157e2d1b1db1e873c4194e` (2026-11-19; plan PR #1 merged).  
**External baseline checked:** HybridCPU-Compilers `master@94f59223b36659c9162620224f91349ac79fb896` (plan PR #4 merged).  
**Backlog:** CW-INT-13; upstream dependencies CW-INT-04/06/08/10/11 have no independently qualified end-to-end stateful receipts in this change.

## Implemented and owned

`CircuitWeave.HWIR.HwSequentialIntentPreflight.Inspect` accepts a standalone, explicit `cw-sequential-intent/v1` Core-side contract and existing `hwir/v0.1` `HwDesign`. It performs bounded HWIR structural preflight, exact canonical HWIR SHA-256 pin validation, top-reachable hierarchy closure, clock/reset/enable/stall binding checks, RAM 1R/1W geometry/latency/read-during-write and alias-port checks, ready-valid binding/direction/hold declarations, and CPU inventory/refusal invariants. It does **not** assume managed arrays are SRAM or schedule software VLIW as RTL cycles.

The contract is a **separate consumer-side intent representation**; there is no new node discriminator, change to canonical HWIR v0.1 serialization, compiler pipeline, executor, evidence gate, or HardwareBridge exporter. Existing deserializers/Studio consumers are unaffected. The API deliberately only returns `Refused` or `Blocked`, with `CanEmitOrAcceptRtl == false`. It never calls the Coordinator or qualifies user-supplied SHA as Golden bytes. The known fourth scheduler rank remains `unresolved`; all externally asserted rank4 choices are refused. Four SMT contexts, eight typed lanes, HardPinned lane 6, replay and trap intent are checked as conservative inventory facts only.

**Important limitation:** a valid memory wiring contract does not create a functional memory operation: current `HwMemoryNode` contains geometry but no physical read/write-port connection semantics, arbitration, collision behavior, or candidate emitter. The preflight refuses undefined collision semantics, unqualified multiport, byte-enable, and non-one-cycle reads; even explicit `OldData`/`NewData` is a *declaration*, not Golden-derived behavior. Ready-valid `HoldPayloadWhileStalled` is also declaration, not a temporal assertion receipt.

## Migration and version rules

1. Keep Golden C# unchanged; calculate a current independently captured byte digest externally, never from a source Git commit alone.
2. Construct normal `HwDesign` with `hwir/v0.1` types and immutable module/instance hierarchy through existing owners. Compute `CanonicalHwirSha256` using `CanonicalHwirSerializer.ComputeSha256`.
3. Supply `HwSequentialIntentV1` explicitly from a reviewed manifest: a clock binding for every stateful module, one memory port binding per memory node, one ready-valid binding per channel, optional CPU inventory. Pin source SHA-256 as identity only; this class **cannot verify source bytes**.
4. Inspect as an optional preflight, handle both `Refused` and `Blocked` as **No-Go for RTL/acceptance**, and pass future reviewed stateful designs to the **existing** Coordinator / Bindings / Roslyn / CIRCT / ToolBridge / independent P06 runner when those components actually support them. Never map `Blocked` to `Accepted`.
5. Changes to the intent version must be explicitly rejected until a reviewed migration exists. Canonical HWIR v0.1 wire format is unchanged.

## Regression matrix and reproducibility

```sh
dotnet --info
dotnet run --project tests/CircuitWeave.CWINT13.SequentialIntent.Smoke/CircuitWeave.CWINT13.SequentialIntent.Smoke.csproj -c Release
dotnet run --project tests/CircuitWeave.ClockedEnable.Smoke/CircuitWeave.ClockedEnable.Smoke.csproj -c Release -- /absolute/disposable/output
```

`SequentialIntent.Smoke` contains synthetic **structural** fixture assertions: baseline counter, reset edge/polarity/kind, enable/stall, digest/version mutation, memory missing/alias/latency/undefined RDW, ready-valid hold refusal, four SMT / eight typed lanes / HardPinned 6, rank4 guesses, unqualified replay/trap and cancellation. Its baseline result is **Blocked**; it does **not** invoke a native simulator and must not be reported as a Golden-vs-RTL test.

Execution in the authoring environment: **NotRun** for .NET 11 (`dotnet` is absent), Icarus/Verilator/CIRCT/native EDA (absent), and genuine Golden byte replay (local source and source-snapshot prerequisites unavailable). GitHub connector reads/writes were possible; the container cannot resolve `github.com` for direct clone. These checks must be re-run on a suitable host; record full command, process exit, raw stdout/stderr SHA-256, source-before/after SHA-256, actual emitted RTL digest and independent observer receipts. Do not treat a smoke fixture or emission as a proof.

## Downstream No-Go / blockers

- **CW-INT-04/06:** independently attest exact source closure, typed symbol/CFG semantics and transition function; external clock/reset/stall intent must match Golden observations.
- **CW-INT-08:** stateful HWIR→real CIRCT RTL lowering with correct register/memory semantics and stable source maps, native tool pins and no second executor.
- **CW-INT-10/11:** independent Golden step oracle + native multicycle RTL comparison and negative witnesses (wrong reset/edge/enable, read/write alias/latency/collision, stalled channel, duplicated/lost retire on replay/trap), canceled/timeout/pin/symlink tests via the existing ToolBridge.
- **Scheduler/Processor:** fourth rank is undefined (three non-owner writes, four reads). HardPinned lane6 legality, store/replay, trap ordering, per-cycle memory and 4 SMT × 8 lane composition require source-authoritative external versions and qualified temporal receipts. No canonical accepted CPU top exists; P16 remains **INCOMPLETE**.
- **Physical targets:** target observation, FPGA/ASIC signoff not attempted; structural metadata is never Physical signoff.

Related: [master plan](../roadmap/circuitweave/11_Compiler_Pipeline_Automation_Master_Plan.md), [CW-INT packages](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md), [P16 incomplete](P16_Processor_Traceability_20261114.md), [HardwareBridge plan PR #4](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/4).


## Follow-up after merged #6 — hierarchical port and RAM path hardening

**Base for this follow-up:** Core `master@26724fc70a1cb7c403aa50d8e0f41383202a22ac`. No Golden/Bridge/Studio changes.

The existing `cw-sequential-intent/v1` and `hwir/v0.1` wire contracts are **unchanged**. The optional Core preflight is tightened monotonically: a malformed design which previously returned `Blocked` now returns `Refused`. Neither outcome authorizes RTL lowering or an evidence promotion.

New bounded diagnostics:

| Code | New refusal |
|---|---|
| `CW-INT13-018` | Declared module ports drift from its hardware contract. |
| `CW-INT13-019` | `HwMemoryNode.Contract` disagrees with the module's single RAM contract; multiple RAM nodes remain unsupported by the v1 module contract. |
| `CW-INT13-020` | Child clock/reset is wired into parent data rather than parent clock/reset; instance output drives an input/clock/reset or has a duplicate driver. |
| `CW-INT13-021` | RAM read data is bypass-driven from a normal operation/instance output, not a modeled RAM read-result node. |
| `CW-INT13-023` | Stateful module or node lacks explicit source-origin metadata. The metadata is **not** byte attestation. |

Additional conservative preflight requirements: a stall declaration must have a distinct enable port; register next-state cannot be supplied by an output port, and enable-policy cannot be inferred when reset or enable is absent. All six 1R/1W RAM port identities must be distinct. Cross-module clock/reset mapping and driver ownership are checked through the already existing `HwInstanceNode` mapping, without introducing a second elaborator.

### Why the RAM fixture changed

The previous synthetic fixture used `HwOutputDriveNode("fixture_drive", "rdata", "wdata")`. This is a direct write-data bypass, not memory read semantics. The **baseline fixture now leaves the read-data output unimplemented** and reports `Blocked` (by design). The former bypass is retained as an explicit negative mutation, which now must return `Refused/CW-INT13-021`.

The new two-module wrapper fixture is a canonical **candidate graph only**: a combinational top wraps an enabled, synchronous-reset child register, and port mappings are tested for correct kinds, swapped data/clock, swapped data/reset, input output-mapping, and double drivers. Even the unmutated case returns `Blocked`; no cross-module sequential admission has been added to `BoundedHwirSemanticValidator`.

### Validation status

The source patch and mutation tests are committed, but actual .NET/native execution remains **NotRun** in the authoring environment (no installed `dotnet`, `iverilog`, `verilator` or CIRCT). A real CI run must record actual command, exit status, stderr/stdout SHA-256 and repeatable source identity. These tests only validate preflight refusal behavior; they do not replace CW-INT-08/10/11 independent multicycle receipts.

The [P16 incomplete status](P16_Processor_Traceability_20261114.md), rank4 unknown, HardPinned lane6 legality, store/replay and trap ordering, per-cycle RAM and physical signoff **remain Blocked**. Full CPU top remains **INCOMPLETE**.
