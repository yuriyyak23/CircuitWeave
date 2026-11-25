# Tool Bridge and Compiler Orchestration (.NET 11)

Current boundary (2026-11-26): [PinnedProcessToolBridge](../../src/CircuitWeave.ToolBridge/PinnedProcessToolBridge.cs) is a bounded trusted-local Linux process adapter, not a sandbox. Executable path hashing and argv/environment pinning do not eliminate path-to-exec races or hostile descendants. Production CIRCT EmitAsync still refuses HWC0709. Candidate bytes, external invocation, independently verified proof, authority receipt and accepted RTL are different stages. [CW-INT-14 security history](../implementation/CW_INT_14_Approved_Isolation_Audit.md) and [current gates](../current/STATUS.md) distinguish approved OS isolation from trusted-host execution. No native invocation was performed in this review.

## Reason for the extension

`Task.Run(Action)` and `Task.Run(Func<T>)` enqueue synchronous C# work on ThreadPool. They are useful (with bounded concurrency) for CPU-bound Roslyn and internal analysis, **not** to run CIRCT, Verilator, Yosys, FuseSoC or FPGA programs. External tools are native processes and require explicit executable identity, argv, working directory, environment, stdout/stderr, cancellation and tool provenance. File and process I/O should remain asynchronous, without fake `Task.Run(() => process.WaitForExit())`.

## Two separately scoped assemblies

- **CircuitWeave.ToolBridge**: `IHardwareToolBridge`, `PinnedProcessToolBridge`, `PinnedTool`, `ToolInvocation`, `ToolInvocationResult`. Implements actual, reusable subprocess launcher. No RTL semantics. `LegacyExternalToolRunnerAdapter` integrates with the existing v0.2 `IExternalToolRunner`. `BoundedManagedWorkScheduler` only handles CPU-bound *trusted* managed work.
- **CircuitWeave.Orchestration**: `HardwareCompilationCoordinator`, `IHardwareCompilationCoordinator`, `HardwareBuildSession`, stage reports. It calls Bindings → Roslyn → HWIR validator → backend → independent verification → evidence gate, refuses on unknowns and unimplemented stages. It does not replace frontend/importer, HWIR or CIRCT implementations.

## Process policy

1. No implicit `PATH` resolution. Each logical tool ID resolves to a specific absolute executable path and SHA-256; digest is verified *before* execution.
2. No shell: `UseShellExecute=false` and distinct `ArgumentList` entries. No command string concatenation.
3. Explicit working directory and environment allowlist (ambient environment cleared). For tools needing `PATH`, `HOME`, `TMPDIR`, `LD_LIBRARY_PATH` or SDK configuration, callers must supply deliberate exact values in the tool profile and record their identities; never forward secrets casually.
4. Finite timeout, cancellation token, process-tree kill, concurrent stdout/stderr drains and captured output limit. A truncated result cannot pass the acceptance gate.
5. Nonzero exit is a result, **not success**. Tool return code, executable digest, output and elapsed time must be linked to source/IR/target digests by higher-level evidence.
6. This is **not an isolation sandbox**: an attacker-controlled executable can act with the service's OS privileges. Use separate containers/least privilege/ephemeral workspaces for untrusted binaries, and validate file/directory ownership and all input paths.

## Future integration (when CIRCT backend is actually implemented)

```csharp
var tool = new PinnedTool("circt-opt", "/opt/circt/bin/circt-opt", "<actual-sha256>");
var bridge = new PinnedProcessToolBridge([tool]);
var result = await bridge.InvokeAsync(new ToolInvocation(
    "circt-opt",
    ["--version"],
    "/work/build-123",
    TimeSpan.FromMinutes(2),
    Environment: new Dictionary<string,string> { ["PATH"] = "/usr/bin:/bin" }),
    cancellationToken);
if (!result.Succeeded) throw new InvalidOperationException("CIRCT tool refused");
```

The example is *not* a qualified SystemVerilog emission pipeline; `--version` validates only the selected executable's invocation path. The real CIRCT adapter will use the existing `IExternalToolRunner` or the richer `IHardwareToolBridge` with deterministic MLIR input/output artifact hashes.

## Limits and status

The orchestration service composes **existing v0.2 interfaces**, but frontend, HWIR validation, CIRCT compilation and verification remain explicitly unimplemented. `HwBindingStatus.Verified` by itself is not sufficient: a matching lock, independent passing ladder and `IHardwareBindingEvidenceGate` are mandatory. No bridge is permitted to upgrade `proposed` or `blocked` status by launching a subprocess.

### Relevant Microsoft guidance
- [Process improvements in .NET 11](https://devblogs.microsoft.com/dotnet/process-api-improvements-in-dotnet-11/)
- [Async for CPU-bound vs I/O-bound work](https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/async-scenarios)
- [Process redirected output and deadlocks](https://learn.microsoft.com/dotnet/api/system.diagnostics.processstartinfo.redirectstandardoutput)
