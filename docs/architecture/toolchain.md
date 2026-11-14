# .NET 11/C# 15 and RTL toolchain

`global.json` pins `11.0.100-rc.2.26504.105`, taken from the verified Golden HybridCPU-v2 `global.json` snapshot to avoid an unqualified SDK upgrade. Framework is `net11.0`; `LangVersion` is 15.0 for compiler host. Later versions need a dedicated compatibility PR.

The Roslyn adapter currently references Roslyn compiler assemblies shipped by the **pinned .NET SDK**. This is a scaffold expedient, not a production NuGet binary contract. Future work must pin NuGet packages, analyze assembly/load contexts, test incremental generators separately, and qualify SDK/Roslyn upgrades.

CIRCT should run out-of-process initially. Its `hw`, `comb` and `seq` dialects and executable versions must be locked; no assumption a mature CIRCT .NET fork exists. Experimental MLIR.NET and native C API integration must remain behind `IHardwareBackend`.

Required independent verification (future): original Golden C# vectors, Verilator/cocotb or equivalent RTL sim, bitvector SMT, EQY for RTL-to-RTL when appropriate, Yosys synthesis and named FPGA STA. A dotnet build is **not** a synthesis or equivalence PASS.

Local env lacks .NET11 SDK; build has to run in CI and any failures must be reported as actual failures.
