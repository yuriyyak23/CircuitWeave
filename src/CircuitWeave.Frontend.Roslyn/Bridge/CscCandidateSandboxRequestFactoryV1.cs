using System.Collections.Immutable;
using CircuitWeave.RoslynSandbox;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Maps already audited candidate Csc file rows into the immutable sandbox request.
/// The compiler profile remains an explicit caller input and is not claimed to be derived
/// from the Csc argv; unsupported file-valued token kinds refuse the entire mapping.
/// </summary>
public static class CscCandidateSandboxRequestFactoryV1
{
    /// <summary>Versioned identity of this candidate-only resolver-to-sandbox mapping.</summary>
    public const string Schema = "circuitweave.csc-candidate-sandbox-request-factory/v1";

    /// <summary>
    /// Maps supported audited file rows to a frozen request. The caller-supplied compiler
    /// profile is not checked against the captured Csc options and does not establish execution.
    /// </summary>
    public static RoslynGeneratorSandboxRequest Create(
        CscCandidateInputResolverV1.Result candidate,
        RoslynSandboxBlob compilerProfile,
        RoslynSandboxPin roslyn,
        RoslynSandboxPin runtime,
        RoslynSandboxPin driver,
        RoslynSandboxLimits limits)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (candidate.Schema != CscCandidateInputResolverV1.Schema || candidate.Status != "CandidateOnly" ||
            candidate.Execution != "NotEstablished" || candidate.Provenance != "NotEstablished" ||
            candidate.Admission != "NotAdmitted" || candidate.ProjectRole != "primary")
            throw new InvalidDataException("Only an audited primary CandidateOnly resolver result can be mapped.");

        if (candidate.Inputs.IsDefaultOrEmpty)
            throw new InvalidDataException("Audited primary candidate has no frozen file inputs.");

        ImmutableArray<string> unsupported = candidate.Inputs
            .Where(input => input.TokenKind is not ("source" or "reference" or "analyzer" or "analyzer-config" or "additional" or "embedded"))
            .Select(input => input.TokenKind).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToImmutableArray();
        if (!unsupported.IsEmpty)
            throw new InvalidDataException("Sandbox mapping does not yet support Csc file-valued token kind(s): " + string.Join(",", unsupported));

        RoslynSandboxBlob[] Inputs(string kind) => candidate.Inputs
            .Where(input => input.TokenKind == kind)
            .OrderBy(input => input.TokenOrdinal)
            .Select(input => RoslynSandboxBlob.FromFrozenImmutableArray(input.SandboxRelativePath,
                input.Bytes, input.Sha256, input.OriginalVirtualPath))
            .ToArray();

        return new RoslynGeneratorSandboxRequest(compilerProfile,
            Inputs("source"), Inputs("reference"), Inputs("analyzer"), Inputs("additional"),
            roslyn, runtime, driver, limits, Inputs("analyzer-config"), Inputs("embedded"));
    }
}
