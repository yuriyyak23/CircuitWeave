// CW-INT-03 Core-only staged index tests. Production fixture smoke is opt-in
// via --stage and requires separately reviewed SHA pins (never read from the index).
using System.Security.Cryptography;
using CircuitWeave.Frontend.Roslyn.Bridge;

internal static class StagedV2Tests
{
    private static BridgeRootSelection Root(string type, string method, int? token) =>
        new(type, method, token, Array.Empty<string>(), Array.Empty<string>());

    private static BridgeV2StagedImportRequest Request(string workspace, string indexSha,
        string closureSha, BridgeRootSelection root, string indexPath = "index.json") =>
        new(workspace, indexPath,
            new BridgeV2ReviewedPins(indexSha, closureSha, [root]));

    private static void Require(bool condition, string context)
    {
        if (!condition) throw new InvalidOperationException("FAIL staged v2: " + context);
        Console.WriteLine("PASS staged v2: " + context);
    }

    private static void Refusal(BridgeV2IndexResult result, BridgeImportState state, string code)
    {
        Require(result.State == state && result.Diagnostic.Code == code,
            $"expected {state}/{code}; got {result.State}/{result.Diagnostic.Code}: {result.Diagnostic.Message}");
    }

    private static string Sha(byte[] value) => Convert.ToHexString(SHA256.HashData(value));

    public static void Local(string workspace, byte[] realIndex, string independentIndexSha,
        string independentClosureSha)
    {
        string path = Path.Combine(workspace, "index.json");
        File.WriteAllBytes(path, realIndex);
        BridgeRootSelection selected = Root("Processor", "Tick", 100663298);
        var request = Request(workspace, independentIndexSha, independentClosureSha, selected);
        var accepted = BridgeV2StagedSourceImporter.Import(request);
        Refusal(accepted, BridgeImportState.Candidate, "CWINT03_V2_UNQUALIFIED_CLOSURE");
        Require(accepted.Inputs is { Count: 1200 }, "read 1200 real temp source files");
        Require(accepted.Roots is { Count: 1 }, "root is still an unqualified selector");

        Refusal(BridgeV2StagedSourceImporter.Import(request with
            { ReviewedPins = request.ReviewedPins with { ExpectedRoots = [Root("Other", "Tick", 100663298)] } }),
            BridgeImportState.Rejected, "CWINT03_V2_ROOT_PIN");
        Refusal(BridgeV2StagedSourceImporter.Import(request with
            { ReviewedPins = request.ReviewedPins with { ExpectedIndexSha256 = "" } }),
            BridgeImportState.Rejected, "CWINT03_V2_PIN_MISSING");
        Refusal(BridgeV2StagedSourceImporter.Import(request with
            { ReviewedPins = request.ReviewedPins with { ExpectedLiveClosureSha256 = "" } }),
            BridgeImportState.Rejected, "CWINT03_V2_PIN_MISSING");
        Refusal(BridgeV2StagedSourceImporter.Import(request with
            { IndexRelativePath = "../index.json" }),
            BridgeImportState.Rejected, "CWINT03_PATH");

        byte[] corruptIndex = (byte[])realIndex.Clone();
        corruptIndex[^1] ^= 1;
        File.WriteAllBytes(path, corruptIndex);
        Refusal(BridgeV2StagedSourceImporter.Import(request),
            BridgeImportState.Rejected, "CWINT03_V2_STAGE_INDEX_SHA");
        File.WriteAllBytes(path, realIndex);

        File.Move(path, path + ".away");
        Refusal(BridgeV2StagedSourceImporter.Import(request),
            BridgeImportState.Blocked, "CWINT03_V2_STAGE_IO");
        File.Move(path + ".away", path);
        if (!OperatingSystem.IsWindows())
        {
            File.Move(path, path + ".real");
            try
            {
                File.CreateSymbolicLink(path, path + ".real");
                Refusal(BridgeV2StagedSourceImporter.Import(request),
                    BridgeImportState.Blocked, "CWINT03_V2_STAGE_IO");
            }
            finally
            {
                File.Delete(path);
                File.Move(path + ".real", path);
            }
        }

        string source = Path.Combine(workspace, accepted.Inputs![0].RelativePath
            .Replace('/', Path.DirectorySeparatorChar));
        byte[] originalSource = File.ReadAllBytes(source);
        try
        {
            File.WriteAllBytes(source, [0x00, 0x01, 0x02]);
            Refusal(BridgeV2StagedSourceImporter.Import(request),
                BridgeImportState.Rejected, "CWINT03_STALE_BYTES");
        }
        finally
        {
            File.WriteAllBytes(source, originalSource);
        }
        Refusal(BridgeV2StagedSourceImporter.Import(request),
            BridgeImportState.Candidate, "CWINT03_V2_UNQUALIFIED_CLOSURE");
        Require(Sha(File.ReadAllBytes(path)) == independentIndexSha,
            "staged index is unchanged after all mutations");
    }

    // Called only after GitHub Actions checks out an exact Bridge commit using
    // explicit read-only credentials and runs its real production fixture writer.
    // Fixture is SYNTHETIC; this is cross-repo transport parity, not Golden Csc proof.
    public static int External(string[] args)
    {
        if (args.Length != 4 || args[0] != "--stage")
        {
            Console.Error.WriteLine("Usage: --stage <owned-staging-dir> <reviewed-index-sha> <reviewed-closure-sha>");
            return 2;
        }
        try
        {
            var request = Request(args[1], args[2], args[3], Root("Fixture", "F", null));
            BridgeV2IndexResult result = BridgeV2StagedSourceImporter.Import(request);
            Refusal(result, BridgeImportState.Candidate, "CWINT03_V2_UNQUALIFIED_CLOSURE");
            Require(result.Inputs is { Count: > 0 } &&
                    result.Inputs.Any(i => i.Role == "source"),
                "production Bridge v2 emitter staged actual bytes, still unqualified");
            Require(result.IndexSha256 == args[2] && result.ClosureSha256 == args[3],
                "independently reviewed CI pins matched raw producer bytes");
            Require(result.Inputs!.Any(i => i.Role == "metadata-only"),
                "source and metadata-only roles remain distinct");

            // Negative PE/PDB mutation is only exercised if those roles occur
            // in this particular producer fixture. Otherwise report NotRun.
            foreach (string role in new[] { "source", "metadata-only", "compiler-pe", "compiler-pdb" })
            {
                BridgeCapturedInput? item = result.Inputs.FirstOrDefault(i => i.Role == role);
                if (item is null)
                {
                    Console.WriteLine("NOTRUN external v2 " + role + " mutation (fixture has no such role)");
                    continue;
                }
                string file = Path.Combine(args[1], item.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                byte[] original = File.ReadAllBytes(file);
                try
                {
                    File.WriteAllBytes(file, [0x00, 0xF0]);
                    BridgeV2IndexResult rejected = BridgeV2StagedSourceImporter.Import(request);
                    Refusal(rejected, BridgeImportState.Rejected, "CWINT03_STALE_BYTES");
                }
                finally { File.WriteAllBytes(file, original); }
            }
            Refusal(BridgeV2StagedSourceImporter.Import(request),
                BridgeImportState.Candidate, "CWINT03_V2_UNQUALIFIED_CLOSURE");
            Console.WriteLine("PASS actual Bridge producer -> Core reader, SYNTHETIC-ONLY (no Golden Csc)");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
