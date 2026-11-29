# Goals and non-goals

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

Build a source-identity-safe C# → portable HWIR → SystemVerilog toolchain for supported hardware profiles, including ordinary C# projects and selected HybridCPU parts. For HybridCPU, retain Golden ISE as an independent oracle. Support component authoring and explicit external-IP contracts without requiring migration to a new CPU codebase.

## Non-negotiable invariants

Not arbitrary C#/.NET/BCL synthesis. No fabricated proof of clock/heap/exception semantics. Not an FPGA/ASIC-qualified CPU by compiling successfully.

## Initial work

Source inventory, admission profiles, negative diagnostics, deterministic ownership.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
