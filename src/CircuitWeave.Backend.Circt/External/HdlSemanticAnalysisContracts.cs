// EXT-04: read-only SystemVerilog analysis. External diagnostics are not verification evidence.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Backend.Circt.External;

/// <summary>Exact, ordered translation-unit sources, preprocessor policy and checked digest.</summary>
public sealed record HdlAnalysisInput(IReadOnlyList<string> SourceFiles,
    IReadOnlyList<string> IncludeRoots, IReadOnlyDictionary<string, string> Defines,
    string TopModule, string SourceSetDigest)
{
    /// <summary>Absolute, operator-owned snapshot directory; never an arbitrary project root.</summary>
    public string SnapshotRoot { get; init; } = string.Empty;

    /// <summary>Complete source/include closure: relative UTF-8 paths -> lower-case SHA-256.</summary>
    public IReadOnlyDictionary<string, string> SourceSha256 { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
}

/// <summary>Untrusted, source-pinned diagnostic; columns use the native tool's 1-based convention.</summary>
public sealed record HdlAnalysisDiagnostic(string Code, string Severity, string Message,
    string? SourceFile, int? Line, int? Column)
{
    public string? SourceSha256 { get; init; }
}

/// <summary>Raw semantic observation; Completed means tool diagnostics were consumed, NOT proof.</summary>
public sealed record HdlAnalysisObservation(IReadOnlyList<HdlAnalysisDiagnostic> Diagnostics,
    string? ExternalAstDigest, string? ToolInvocationDigest)
{
    public bool Completed { get; init; }
    public int? ExitCode { get; init; }
    public string? SourceSetDigest { get; init; }
    public string? ExecutableSha256 { get; init; }
}

/// <summary>Read-only slang/Surelog adapter; no AST -> HWIR conversion or evidence promotion.</summary>
public interface IExternalHdlSemanticAnalyzer
{
    Task<HdlAnalysisObservation> AnalyzeAsync(HdlAnalysisInput input, CancellationToken cancellationToken);
}

/// <summary>Immutable identity for an already registered PinnedProcessToolBridge executable.</summary>
public sealed record HdlToolPin(string ToolId, string ExecutableSha256,
    string ExactVersionStdout);
