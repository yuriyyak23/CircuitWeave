// EXT09: candidate-only SystemRDL/PeakRDL integration. This does not qualify IP or RTL.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.IP.External;

public enum CsrBusProtocol { Apb4, Axi4Lite }
public enum CsrEndianness { Little, Big }
public enum CsrSoftwareAccess { ReadOnly, WriteOnly, ReadWrite }
public enum CsrGenerationStatus { Unavailable, Rejected, Candidate }

/// <summary>One flat, whole-word software-visible register. No HW-side mutations/side effects.</summary>
public sealed record CsrRegister(string Name, uint ByteOffset, int WidthBits,
    ulong ResetValue, CsrSoftwareAccess Access);

/// <summary>Bounded, flat, 32-bit CSR map. Big-endian and protocols without byte strobes fail closed.</summary>
public sealed record CsrRegisterMap(string Name, CsrBusProtocol Bus, CsrEndianness Endian,
    int RegisterWidthBits, bool ByteEnables, IReadOnlyList<CsrRegister> Registers);

/// <summary>Exact trusted installation: executable SHA plus independently reviewed interpreter,
/// Python wheel, entry point and plugin closure SHA. Empty/latest pins are never accepted.</summary>
public sealed record CsrToolPin(string ToolId, string Version, string ExecutablePath,
    string ExecutableSha256, string DependencyClosureSha256);

/// <summary>A prevalidated, argument-vector-only command, to be executed exclusively by a
/// separately approved host wrapping the existing pinned ToolBridge.</summary>
public sealed record CsrToolCommand(string Id, string ToolId, IReadOnlyList<string> Arguments);

/// <summary>Relative paths are inside a fresh, host-controlled, isolated directory;
/// they are NOT interpreted relative to the opened project or user workspace.</summary>
public sealed record CsrGenerationPlan(CsrToolPin Pin, CsrRegisterMap Specification,
    string InputRelativePath, ReadOnlyMemory<byte> InputBytes, string InputSha256,
    IReadOnlyList<CsrToolCommand> Commands, IReadOnlyList<string> ExpectedOutputs)
{
    public string TargetSha256 { get; init; } = "";
}

/// <summary>Bounded redacted execution receipt from the approved ToolBridge host.
/// ExitCode 0 is NOT evidence of correct CSR behavior.</summary>
public sealed record CsrToolReceipt(string CommandId, string ExecutableSha256,
    string DependencyClosureSha256, string ReportedVersion, string InvocationSha256,
    int ExitCode, bool OutputTruncated)
{
    /// <summary>SHA-256 of exact EXT09 command identity including source, target,
    /// tool/dependency pins, argv and expected outputs. Supplied by trusted host;
    /// validated against CsrContract.CommandDigest; never an equivalence proof.</summary>
    public string CommandSha256 { get; init; } = "";
}

public sealed record CsrOutputArtifact(string RelativePath, ReadOnlyMemory<byte> Bytes,
    string DeclaredSha256);

public sealed record CsrApprovedHostResult(IReadOnlyList<CsrToolReceipt> Receipts,
    IReadOnlyList<CsrOutputArtifact> Artifacts);

/// <summary>Adapter boundary only, not an executor or registry. Trusted host must obtain user
/// approval, pin and hash its entire runtime closure, deny network/plugins/workspace code,
/// stage inputs safely and use IHardwareToolBridge. Null means unavailable.</summary>
public interface IApprovedCsrToolHost
{
    Task<CsrApprovedHostResult?> RunAsync(CsrGenerationPlan plan, CancellationToken cancellationToken);
}

/// <summary>Original scaffold request; typed EXT09 values are additive for ABI compatibility.
/// RegisterContractDigest is SHA-256 of canonical SystemRDL source from Specification.</summary>
public sealed record ExternalRegisterGenerationRequest(string RegisterContractDigest,
    string BusProtocol, string TargetDigest, IReadOnlyList<string> RequestedOutputFormats)
{
    public CsrRegisterMap? Specification { get; init; }
    public CsrToolPin? ToolPin { get; init; }
}

/// <summary>Candidate output identity only. No independently verified RTL or IP qualification.</summary>
public sealed record ExternalRegisterGenerationObservation(string? RtlDigest,
    string? CHeaderDigest, string? RegisterDocumentationDigest, string? ToolInvocationDigest)
{
    public CsrGenerationStatus Status { get; init; } = CsrGenerationStatus.Unavailable;
    public string DiagnosticCode { get; init; } = "EXT09_UNAVAILABLE";
    public string? CanonicalSourceSha256 { get; init; }
    public string? TargetSha256 { get; init; }
    public IReadOnlyDictionary<string, string> OutputSha256 { get; init; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>());
}

public interface IExternalRegisterGenerator
{
    Task<ExternalRegisterGenerationObservation> GenerateAsync(
        ExternalRegisterGenerationRequest request, CancellationToken cancellationToken);
}
