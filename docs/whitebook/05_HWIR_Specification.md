# Portable HWIR 0.1

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

The intended HWIR is a versioned module graph capable of expressing ports, bitvectors, combinational operations, state, hierarchy, memory, channels, assertions, contracts and origins independently of CIRCT and target providers. A representable concept is not necessarily admitted by the current validator.

## Non-negotiable invariants

Operations have explicit wrap/trap/shift/compare rules. State S(t+1) changes at a specified edge; reset, priority and enable are required. No implicit FPGA RAM assumptions or semantic inference from CLR field types.

## Implemented validation boundary

The [status record](../current/STATUS.md) identifies the canonical codec and bounded validator. Its reviewed scope includes two-state combinational acyclic hierarchy and one rising-clock synchronous state; it does not establish inferred RAM, asynchronous reset, unknown state, shifts, floating point, IP, scheduling or equivalence. Consult the validator and tests for the exact accepted shapes; do not infer admission from this design chapter.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
