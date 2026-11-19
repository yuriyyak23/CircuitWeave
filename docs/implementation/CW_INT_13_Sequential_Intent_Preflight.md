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
