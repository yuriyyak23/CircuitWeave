using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Source-pinned normal-path contract for the bounded Cpu.Step slice.</summary>
internal sealed record PinnedStep(
    IMethodSymbol Step,
    IMethodSymbol ProcessOp,
    IInvocationOperation ProcessInvocation,
    IReturnOperation NormalReturn,
    string SourcePath,
    string SourceSha256,
    string ProcessSourcePath,
    string ProcessSourceSha256,
    string SemanticDigest,
    string InterruptRefusal,
    string HaltRefusal)
{
    internal const string StepDocumentationId =
        "M:emu8080.Core.Cpu.Step(emu8080.Core.Memory)";

    internal const string ProcessOpName = "ProcessOp";

    internal bool SupportsNormalRetirement => true;
}
