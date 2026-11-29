# .NET 11 compiler host

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

Target .NET 11 and C# 15 for compiler tooling and component authoring. Host may use modern language features, typed DTOs and STJ. Hardware source profile is a separately versioned restricted subset. Pin SDK/Roslyn tools, preserve Golden ISE SDK RC2 comparison lane.

## Non-negotiable invariants

Do not treat all C#15 constructs as hardware. CW host pins stable 11.0.100 (roll-forward/prerelease disabled). Golden reference RC2 is a separate comparison lane; upgrades require scoped qualification. SDK Roslyn references coexist with centrally pinned NuGet Microsoft.CodeAnalysis 5.12.0; resolved graph NOT RUN. Build success not RTL equivalence.

## Initial work

Review resolved assembly identities and runtime loading before changing pins. See [toolchain](../architecture/toolchain.md). Original Whitebook parity remains UNVERIFIED_MISSING_SOURCE.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
