# IP binding and templates

**CircuitWeave Whitebook v0.2** · .NET 11 host · architecture/design, not implemented compiler.

## Contract

IHardwareIpProvider discovers candidates using FuseSoC, IP-XACT, PULP Common Cells, AXI, OpenTitan, Intel and ASIC macro providers. PeakRDL and reggen may generate register RTL. Every candidate has version, licence, source/dependency digests, parameters and top-level ports.

## Non-negotiable invariants

Match functional, temporal, structural, target technology, licence and independent evidence jointly. Name similarity is insufficient. Wrappers may only preserve declared semantics. FPGA IP is not automatically ASIC IP.

## Initial work

Start with local primitives, then catalog metadata and wrappers.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
