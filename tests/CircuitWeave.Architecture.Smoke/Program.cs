using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Bindings;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

Check(CircuitWeaveContractVersions.Bindings == "hwbindings/v0.2", "bindings contract");
Check(new HwBitVectorType(64).Width == 64, "positive bitvector width");
HardwareBindingEntry draft = new HardwareBindingEntry
{
    BindingId = "test.proposed",
    Status = HwBindingStatus.Proposed
};
Check(draft.Status != HwBindingStatus.Verified, "not verified by default");

// Source archive: Golden AddWord remains proposed, scheduler + SRF blocked.
// This is a manifest parser test, not a Golden/RTL qualification test.
string sample = File.ReadAllText("samples/HybridCPU/bindings.v0.2.json");
HardwareBindingsManifest parsed = HardwareManifestCodec.Parse(sample);
Check(parsed.Bindings.Count == 3, "all three bindings present");
Check(parsed.Bindings[0].Status == HwBindingStatus.Proposed, "AddWord is not verified");
Check(parsed.Bindings[1].Status == HwBindingStatus.Blocked &&
      parsed.Bindings[2].Status == HwBindingStatus.Blocked, "stateful examples blocked");
HardwareBindingsManifest fileLoaded = new HardwareManifestLoader().Load("samples/HybridCPU/bindings.v0.2.json");
Check(HardwareManifestCodec.Sha256(parsed) == HardwareManifestCodec.Sha256(fileLoaded),
    "path reader and text parser agree");
string canonical = HardwareManifestCodec.CanonicalJson(parsed);
Check(HardwareManifestCodec.CanonicalJson(HardwareManifestCodec.Parse(canonical)) == canonical,
    "canonical serialization is idempotent");
Check(HardwareManifestCodec.Sha256(parsed) ==
      HardwareManifestCodec.Sha256(HardwareManifestCodec.Parse(sample.Replace("  ", "    "))),
    "whitespace has no digest impact");

// Reorder both top-level properties and the binding set: normalized digest must not drift.
JsonObject root = JsonNode.Parse(sample)!.AsObject();
JsonObject sortedReverse = new JsonObject();
foreach (KeyValuePair<string, JsonNode?> item in root.Reverse())
    sortedReverse[item.Key] = item.Value?.DeepClone();
JsonArray bindings = sortedReverse["bindings"]!.AsArray();
sortedReverse["bindings"] = new JsonArray(bindings.Reverse().Select(x => x!.DeepClone()).ToArray());
Check(HardwareManifestCodec.Sha256(parsed) ==
      HardwareManifestCodec.Sha256(HardwareManifestCodec.Parse(sortedReverse.ToJsonString())),
    "object property and binding ordering must be canonical");

static void Refuses(string json, string code)
{
    try
    {
        _ = HardwareManifestCodec.Parse(json);
        throw new InvalidOperationException($"Expected {code} rejection.");
    }
    catch (HardwareManifestException ex)
    {
        Check(ex.Code == code, $"Expected {code}, received {ex.Code}: {ex.Message}");
    }
}

Refuses(sample.Replace("\"schemaVersion\": \"hwbindings/v0.2\"",
        "\"schemaVersion\": \"hwbindings/v0.99\""), HardwareBindingDiagnosticCodes.UnknownSchema);
Refuses(sample.Replace("\"schemaVersion\":", "\"schemaVersion\": \"hwbindings/v0.2\", \"schemaVersion\":"),
    HardwareManifestDiagnosticCodes.DuplicateField);
Refuses(sample.Replace("\"moduleName\":", "\"unknownPort\": 1, \"moduleName\":"),
    HardwareManifestDiagnosticCodes.UnknownField);
Refuses(sample.Replace("\"revision\": 1", "\"revision\": 0"),
    HardwareManifestDiagnosticCodes.InvalidValue);
Refuses(sample.Replace("\"status\": \"proposed\"", "\"status\": \"verified\""),
    HardwareManifestDiagnosticCodes.InvalidValue);
Refuses(sample.Replace("\"path\": \"HybridCPU_ISE", "\"path\": \"../HybridCPU_ISE"),
    HardwareManifestDiagnosticCodes.InvalidValue);
Refuses(sample.Replace("\"bindingId\": \"hybridcpu.scalar.addword.v1\"",
        "\"bindingId\": \"hybridcpu.scheduler.global_cycle.v1\""),
    HardwareManifestDiagnosticCodes.DuplicateBinding);
Refuses(sample.Replace("\"memberKind\": \"method\"", "\"memberKind\": \"unknown\""),
    HardwareManifestDiagnosticCodes.InvalidValue);
Refuses(sample.Replace("\"commit\": \"6946ccab9d888f7dae0a4d8e18480f436138acd9\"",
        "\"commit\": \"head\""), HardwareManifestDiagnosticCodes.InvalidValue);
Refuses(sample + "{}", HardwareManifestDiagnosticCodes.InvalidJson);
Refuses(sample.Replace("\"evidence\": []", "\"evidence\": null"),
    HardwareManifestDiagnosticCodes.InvalidValue);

FailClosedHardwareIrValidator validator = new FailClosedHardwareIrValidator();
HwValidationResult invalidDesign = validator.Validate(new HwDesign("hwir/v0.1", "top", [],
    new HwToolchainIdentity("11.0.100-rc.2.26504.105", "15.0", "hwp-scalar-v1", "circt"), []));
Check(!invalidDesign.Accepted && invalidDesign.Validated is null && invalidDesign.Diagnostics.Count > 0,
    "missing top module must produce a diagnostic refusal at bounded HWIR validation");
Console.WriteLine("Architecture + strict Bindings v0.2 smoke PASS (NOT synthesis or C#↔RTL proof).");
