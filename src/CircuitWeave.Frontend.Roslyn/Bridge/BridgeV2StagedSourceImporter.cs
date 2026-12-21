// CW-INT-03: Core-only staging boundary. No dependency on HardwareBridge assemblies.
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// These values must be supplied by a trusted caller from an independently
/// reviewed current capture/lock, NOT extracted from index.json or a Bridge crosswalk.
/// This type is an input contract, not proof that its caller is trustworthy.
/// </summary>
public sealed record BridgeV2ReviewedPins(
    string ExpectedIndexSha256,
    string ExpectedLiveClosureSha256,
    IReadOnlyList<BridgeRootSelection> ExpectedRoots);

public sealed record BridgeV2StagedImportRequest(
    string OwnedWorkspace,
    string IndexRelativePath,
    BridgeV2ReviewedPins ReviewedPins,
    string? ReportedGitHead = null);

/// <summary>
/// Reads the producer's existing index.json + staged inputs without a Bridge reference.
/// Success is only an immutable unqualified file inventory. Roslyn source/body admission
/// belongs to CW-INT-04, and P02/P06/P08 remain separate authorities.
/// </summary>
public static class BridgeV2StagedSourceImporter
{
    public static BridgeV2IndexResult Import(
        BridgeV2StagedImportRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request is null || request.ReviewedPins is null ||
                !IsSha(request.ReviewedPins.ExpectedIndexSha256) ||
                !IsSha(request.ReviewedPins.ExpectedLiveClosureSha256) ||
                request.ReviewedPins.ExpectedRoots is not { Count: >= 1 and <= 32 })
                return Reject("CWINT03_V2_PIN_MISSING",
                    "Caller-owned current index, closure and root pins are all required.");

            // Index path is a caller-owned explicit staging path. Never obtain it from
            // an untrusted index, manifest or crosswalk.
            string root = OwnedFileReader.ValidateWorkspace(request.OwnedWorkspace);
            string relativeIndex = BridgeSidecarImporterV1.SafeRelativePath(request.IndexRelativePath);
            string indexPath = OwnedFileReader.Resolve(root, relativeIndex);
            byte[] indexBytes;
            using (FileStream stream = new FileStream(indexPath, FileMode.Open, FileAccess.Read,
                       FileShare.Read, 65_536, FileOptions.SequentialScan))
            {
                if (stream.Length is < 1 or > BridgeSegmentIndexImporterV2.MaxIndexBytes)
                    return Reject("CWINT03_V2_STAGE_INDEX_SIZE", "Staged index exceeds byte budget.");
                indexBytes = new byte[checked((int)stream.Length)];
                stream.ReadExactly(indexBytes);
                if (stream.ReadByte() != -1)
                    return Reject("CWINT03_V2_STAGE_INDEX_SIZE", "Staged index grew during read.");
            }
            if (Convert.ToHexString(SHA256.HashData(indexBytes)) !=
                request.ReviewedPins.ExpectedIndexSha256)
                return Reject("CWINT03_V2_STAGE_INDEX_SHA",
                    "Staged index does not match the independently reviewed index pin.");

            BridgeV2IndexResult result = BridgeSegmentIndexImporterV2.Import(
                new BridgeV2IndexRequest(indexBytes, root,
                    request.ReviewedPins.ExpectedLiveClosureSha256,
                    request.ReviewedPins.ExpectedIndexSha256, request.ReportedGitHead),
                cancellationToken);
            if (result.State != BridgeImportState.Candidate)
                return result;

            if (result.Roots is null || result.Inputs is null ||
                result.Roots.Count != request.ReviewedPins.ExpectedRoots.Count ||
                !result.Roots.Zip(request.ReviewedPins.ExpectedRoots, EqualRoot).All(x => x))
                return Reject("CWINT03_V2_ROOT_PIN",
                    "Index root selectors disagree with independently expected exact roots.");

            // A source or chunk may not shadow the staged index, even when its hash
            // matches. Index is re-read after the full import to catch post-read edits.
            if (result.Inputs.Any(x =>
                    string.Equals(x.RelativePath, relativeIndex, StringComparison.OrdinalIgnoreCase)))
                return Reject("CWINT03_V2_STAGE_COLLISION", "An input aliases the index.");
            using (JsonDocument doc = JsonDocument.Parse(indexBytes))
                foreach (JsonElement chunk in doc.RootElement.GetProperty("Chunks").EnumerateArray())
                    if (string.Equals(chunk.GetProperty("Path").GetString(), relativeIndex,
                            StringComparison.OrdinalIgnoreCase))
                        return Reject("CWINT03_V2_STAGE_COLLISION",
                            "A chunk aliases the staged index.");
            OwnedFileReader.Verify(OwnedFileReader.Resolve(root, relativeIndex),
                request.ReviewedPins.ExpectedIndexSha256, indexBytes.Length, cancellationToken);
            return result;
        }
        catch (BridgeSidecarImporterV1.BridgeImportRefusal ex)
        {
            return new(new(ex.State, ex.Code, ex.Message));
        }
        catch (OperationCanceledException)
        {
            return new(new(BridgeImportState.Blocked, "CWINT03_V2_CANCELLED", "Import cancelled."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(new(BridgeImportState.Blocked, "CWINT03_V2_STAGE_IO",
                "Staged input missing, changed or unreadable: " + ex.Message));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException
            or OverflowException or JsonException)
        {
            return Reject("CWINT03_V2_STAGE_MALFORMED", "Invalid staged input: " + ex.Message);
        }
    }

    private static bool EqualRoot(BridgeRootSelection a, BridgeRootSelection b) =>
        a.TypeName == b.TypeName && a.MethodName == b.MethodName &&
        a.MetadataToken == b.MetadataToken &&
        a.TypeArguments.SequenceEqual(b.TypeArguments, StringComparer.Ordinal) &&
        a.MethodArguments.SequenceEqual(b.MethodArguments, StringComparer.Ordinal);

    private static bool IsSha(string? s) => s is { Length: 64 } &&
        s.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');

    private static BridgeV2IndexResult Reject(string code, string message) =>
        new(new(BridgeImportState.Rejected, code, message));
}
