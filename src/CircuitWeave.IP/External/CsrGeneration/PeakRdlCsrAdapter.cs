using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.IP.External.CsrGeneration;

/// <summary>PeakRDL candidate adapter. Never starts a subprocess or touches the opened workspace.
/// A production IApprovedCsrToolHost MUST delegate to the existing pinned ToolBridge
/// from a separately trusted isolated host. Without it, this adapter is unavailable.</summary>
public sealed class PeakRdlCsrAdapter(IApprovedCsrToolHost? host = null) : IExternalRegisterGenerator
{
    public async Task<ExternalRegisterGenerationObservation> GenerateAsync(
        ExternalRegisterGenerationRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request is null || request.Specification is null)
            return Refuse(CsrGenerationStatus.Rejected, "EXT09_SPEC");

        byte[] input;
        CsrRegisterMap map;
        try
        {
            CsrContract.Validate(request.Specification);
            map = request.Specification with
            {
                Registers = Array.AsReadOnly(request.Specification.Registers.ToArray())
            };
            input = CsrContract.SystemRdlBytes(map);
        }
        catch (CsrContractException exception)
        {
            return Refuse(CsrGenerationStatus.Rejected, exception.Code);
        }
        string sourceDigest = CsrContract.Sha256(input);
        string protocolName = map.Bus == CsrBusProtocol.Apb4 ? "apb4" : "axi4-lite";
        IReadOnlyList<string> formats = request.RequestedOutputFormats;
        if (!CsrContract.Digest(request.TargetDigest) ||
            !CsrContract.Digest(request.RegisterContractDigest) ||
            request.RegisterContractDigest != sourceDigest ||
            request.BusProtocol != protocolName ||
            formats is not { Count: 3 } ||
            formats.Any(x => x is not ("sv" or "c-header" or "html")) ||
            formats.Distinct(StringComparer.Ordinal).Count() != 3)
            return Refuse(CsrGenerationStatus.Rejected, "EXT09_INPUT_PIN");

        if (host is null || request.ToolPin is null)
            return Refuse(CsrGenerationStatus.Unavailable, "EXT09_TOOL_UNAVAILABLE");

        CsrToolPin pin = request.ToolPin;
        if (!ValidPin(pin))
            return Refuse(CsrGenerationStatus.Rejected, "EXT09_TOOL_PIN");

        ReadOnlyCollection<string> expected = Array.AsReadOnly(new[]
        {
            "rtl/" + map.Name + ".sv",
            "rtl/" + map.Name + "_pkg.sv",
            "include/csr.h",
            "docs/index.html"
        });
        string cpuif = map.Bus == CsrBusProtocol.Apb4 ? "apb4-flat" : "axi4-lite-flat";
        ReadOnlyCollection<CsrToolCommand> commands = Array.AsReadOnly(new[]
        {
            Command("rtl", "regblock", "input.rdl", "-o", "rtl", "--cpuif", cpuif),
            Command("header", "c-header", "input.rdl", "-o", "include/csr.h"),
            Command("docs", "html", "input.rdl", "-o", "docs")
        });
        CsrGenerationPlan plan = new CsrGenerationPlan(pin, map, "input.rdl", input, sourceDigest,
            commands, expected) { TargetSha256 = request.TargetDigest };

        CsrApprovedHostResult? result;
        try
        {
            result = await host.RunAsync(plan, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception)
        {
            // A denied/failed trusted host must not be turned into an apparent success.
            return Refuse(CsrGenerationStatus.Unavailable, "EXT09_HOST_REFUSED");
        }
        if (result is null)
            return Refuse(CsrGenerationStatus.Unavailable, "EXT09_TOOL_UNAVAILABLE");
        if (CsrContract.Sha256(input) != sourceDigest)
            return Refuse(CsrGenerationStatus.Rejected, "EXT09_SOURCE_CHANGED");

        if (result.Receipts is null || result.Receipts.Count != commands.Count ||
            result.Receipts.Any(r => r is null ||
                !commands.Any(c => c.Id == r.CommandId &&
                    r.CommandSha256 == CsrContract.CommandDigest(plan, c)) ||
                r.ExecutableSha256 != pin.ExecutableSha256 ||
                r.DependencyClosureSha256 != pin.DependencyClosureSha256 ||
                r.ReportedVersion != pin.Version || r.ExitCode != 0 ||
                r.OutputTruncated || !CsrContract.Digest(r.InvocationSha256)) ||
            result.Receipts.Select(r => r.CommandId).Distinct(StringComparer.Ordinal).Count()
                != commands.Count ||
            result.Receipts.Select(r => r.InvocationSha256)
                .Distinct(StringComparer.Ordinal).Count() != commands.Count)
            return Refuse(CsrGenerationStatus.Rejected, "EXT09_TOOL_RESULT");

        if (result.Artifacts is null || result.Artifacts.Count != expected.Count ||
            result.Artifacts.Any(a => a is null || !expected.Contains(a.RelativePath) ||
                a.Bytes.Length is < 1 or > 4_194_304 ||
                !CsrContract.Digest(a.DeclaredSha256) ||
                CsrContract.Sha256(a.Bytes.Span) != a.DeclaredSha256) ||
            result.Artifacts.Select(a => a.RelativePath)
                .Distinct(StringComparer.Ordinal).Count() != expected.Count)
            return Refuse(CsrGenerationStatus.Rejected, "EXT09_OUTPUT_HASH");

        ReadOnlyDictionary<string, string> files = new ReadOnlyDictionary<string, string>(
            result.Artifacts.ToDictionary(a => a.RelativePath, a => a.DeclaredSha256,
                StringComparer.Ordinal));
        string rtlAggregate = CsrContract.Sha256(Encoding.UTF8.GetBytes(
            files[expected[0]] + "\n" + files[expected[1]] + "\n"));
        string receiptsDigest = CsrContract.Sha256(Encoding.UTF8.GetBytes(
            string.Join("\n", result.Receipts.OrderBy(r => r.CommandId, StringComparer.Ordinal)
                .Select(r => r.CommandId + ":" + r.InvocationSha256)) + "\n"));
        // Even an internally consistent candidate requires external bus simulation and
        // independently trusted golden observations before it can be qualified.
        return new ExternalRegisterGenerationObservation(
            rtlAggregate, files["include/csr.h"], files["docs/index.html"], receiptsDigest)
        {
            Status = CsrGenerationStatus.Candidate,
            DiagnosticCode = "EXT09_CANDIDATE_ONLY",
            CanonicalSourceSha256 = sourceDigest,
            TargetSha256 = request.TargetDigest,
            OutputSha256 = files
        };
    }

    private static CsrToolCommand Command(string id, params string[] args) =>
        new(id, "peakrdl", Array.AsReadOnly(args));

    private static bool ValidPin(CsrToolPin p) =>
        p.ToolId == "peakrdl" &&
        p.Version is { Length: > 4 and <= 64 } &&
        Regex.IsMatch(p.Version, @"^\d+\.\d+\.\d+(?:[-+][A-Za-z0-9.-]+)?$",
            RegexOptions.CultureInvariant) &&
        !string.IsNullOrEmpty(p.ExecutablePath) &&
        Path.IsPathFullyQualified(p.ExecutablePath) &&
        !p.ExecutablePath.Contains("..", StringComparison.Ordinal) &&
        CsrContract.Digest(p.ExecutableSha256) &&
        CsrContract.Digest(p.DependencyClosureSha256);

    private static ExternalRegisterGenerationObservation Refuse(CsrGenerationStatus status,
        string code) => new(null, null, null, null)
        {
            Status = status,
            DiagnosticCode = code
        };
}
