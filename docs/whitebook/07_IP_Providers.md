# IP binding and templates

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

The provider architecture may evaluate catalogs and formats such as FuseSoC and IP-XACT, with explicit version, licence, source/dependency digests, parameters and ports. Candidate discovery or register generators such as PeakRDL and reggen are integration possibilities, not a claim that these providers are implemented or qualified.

## Non-negotiable invariants

Match functional, temporal, structural, target technology, licence and independent evidence jointly. Name similarity is insufficient. Wrappers may only preserve declared semantics. FPGA IP is not automatically ASIC IP.

## Initial work

Start with local primitives, then catalog metadata and wrappers.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
