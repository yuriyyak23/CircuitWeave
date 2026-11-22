using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Frontend.Roslyn.Bridge;

static class Program
{
    static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    static void MustReject(Action action, string what)
    {
        try { action(); }
        catch (InvalidDataException) { Console.WriteLine("PASS reject " + what); return; }
        throw new Exception("Expected fail-closed refusal: " + what);
    }
    static int Main(string[] args)
    {
        if (args.Length == 6)
        {
            try
            {
                Console.WriteLine(JsonSerializer.Serialize(GeneratedOutputSetV1.Audit(args[0], args[1], args[2], args[3], args[4], args[5])));
                return 0;
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or JsonException or OverflowException)
            { Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message); return 2; }
        }
        if (args.Length != 0) return 64;
        string root = Path.Combine(Path.GetTempPath(), "cw-generated-set-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string[] roles = ["response", "source", "reference", "pe-output", "pdb-output", "generated-output", "generated-output"];
            byte[][] bytes = ["rsp"u8.ToArray(), "src"u8.ToArray(), "ref"u8.ToArray(), "pe"u8.ToArray(), "pdb"u8.ToArray(), "g1"u8.ToArray(), "g2"u8.ToArray()];
            var entries = new List<object>();
            for (int i = 0; i < roles.Length; i++)
            {
                string path = "stage/" + i.ToString("D3") + ".bin";
                string full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllBytes(full, bytes[i]);
                entries.Add(new { ordinal = i, role = roles[i], path, bytes = bytes[i].Length, sha256 = Sha(bytes[i]) });
            }
            byte[] inventory = JsonSerializer.SerializeToUtf8Bytes(new { schema = "circuitweave.csc-execution-inventory/v1", scope = "fixture-only", entries });
            string inventoryPath = Path.Combine(root, "inventory.json"); File.WriteAllBytes(inventoryPath, inventory);
            string snapshot = Path.Combine(root, "generated");
            Directory.CreateDirectory(Path.Combine(snapshot, "nested"));
            File.WriteAllBytes(Path.Combine(snapshot, "nested", "A.g.cs"), bytes[5]);
            File.WriteAllBytes(Path.Combine(snapshot, "B.g.cs"), bytes[6]);
            byte[] set = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.generated-output-set/v1",
                entries = new[] {
                    new { inventoryOrdinal = 5, path = "nested/A.g.cs", bytes = bytes[5].Length, sha256 = Sha(bytes[5]) },
                    new { inventoryOrdinal = 6, path = "B.g.cs", bytes = bytes[6].Length, sha256 = Sha(bytes[6]) }
                }
            });
            string setPath = Path.Combine(root, "generated-set.json"); File.WriteAllBytes(setPath, set);
            string ih = Sha(inventory), sh = Sha(set);
            GeneratedOutputSetV1.Result result = GeneratedOutputSetV1.Audit(root, inventoryPath, ih, setPath, sh, "generated");
            if (result.Status != "SnapshotSetMatched" || result.Files != 2 || result.Execution != "NotEstablished") throw new Exception("Unexpected result.");
            Console.WriteLine("PASS complete set and role byte association");

            File.Delete(Path.Combine(snapshot, "B.g.cs"));
            MustReject(() => GeneratedOutputSetV1.Audit(root, inventoryPath, ih, setPath, sh, "generated"), "missing file");
            File.WriteAllBytes(Path.Combine(snapshot, "B.g.cs"), bytes[6]);
            File.WriteAllBytes(Path.Combine(snapshot, "extra.g.cs"), "extra"u8.ToArray());
            MustReject(() => GeneratedOutputSetV1.Audit(root, inventoryPath, ih, setPath, sh, "generated"), "extra file");
            File.Delete(Path.Combine(snapshot, "extra.g.cs"));
            File.WriteAllBytes(Path.Combine(snapshot, "B.g.cs"), "altered"u8.ToArray());
            MustReject(() => GeneratedOutputSetV1.Audit(root, inventoryPath, ih, setPath, sh, "generated"), "altered bytes");
            File.WriteAllBytes(Path.Combine(snapshot, "B.g.cs"), bytes[6]);
            File.Move(Path.Combine(snapshot, "B.g.cs"), Path.Combine(snapshot, "b.g.cs"));
            MustReject(() => GeneratedOutputSetV1.Audit(root, inventoryPath, ih, setPath, sh, "generated"), "case-only path alteration");
            File.Move(Path.Combine(snapshot, "b.g.cs"), Path.Combine(snapshot, "B.g.cs"));
            var alteredInventory = JsonNode.Parse(inventory)!.AsObject(); alteredInventory["entries"]!.AsArray()[5] = null;
            string nullInventoryPath = Path.Combine(root, "inventory-null.json");
            byte[] nullInventory = JsonSerializer.SerializeToUtf8Bytes(alteredInventory); File.WriteAllBytes(nullInventoryPath, nullInventory);
            MustReject(() => GeneratedOutputSetV1.Audit(root, nullInventoryPath, Sha(nullInventory), setPath, sh, "generated"), "null role row");
            MustReject(() => GeneratedOutputSetV1.Audit(root, inventoryPath, ih, "", sh, "generated"), "missing set manifest path");
            MustReject(() => GeneratedOutputSetV1.Audit(root, inventoryPath, ih, inventoryPath, ih, "generated"), "inventory and set manifest alias");

            string nestedManifest = Path.Combine(snapshot, "nested-set.json");
            File.WriteAllBytes(nestedManifest, set);
            MustReject(() => GeneratedOutputSetV1.Audit(root, inventoryPath, ih, nestedManifest, sh, "generated"), "set manifest inside snapshot");
            File.Delete(nestedManifest);
            string nestedInventory = Path.Combine(snapshot, "nested-inventory.json");
            File.WriteAllBytes(nestedInventory, inventory);
            MustReject(() => GeneratedOutputSetV1.Audit(root, nestedInventory, ih, setPath, sh, "generated"), "inventory inside snapshot");
            File.Delete(nestedInventory);

            string excessive = Path.Combine(root, "excessive"); Directory.CreateDirectory(excessive);
            for (int i = 0; i < 10001; i++) Directory.CreateDirectory(Path.Combine(excessive, i.ToString("D5")));
            MustReject(() => GeneratedOutputSetV1.Audit(root, inventoryPath, ih, setPath, sh, "excessive"), "directory count resource limit");
            Directory.Delete(excessive, true);
            Console.WriteLine("PASS generated snapshot checker negative suite");
            return 0;
        }
        finally { Directory.Delete(root, true); }
    }
}
