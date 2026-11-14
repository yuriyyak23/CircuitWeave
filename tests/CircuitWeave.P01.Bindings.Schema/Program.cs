using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Bindings;

static void Check(bool ok, string label)
{
    if (!ok) throw new Exception("P01 assertion failed: " + label);
}
static void RejectManifest(Action test, string code)
{
    try { test(); }
    catch (HardwareManifestException e)
    {
        Check(e.Code == code, $"manifest diagnostic: expected {code}, got {e.Code}");
        return;
    }
    throw new Exception("P01 expected manifest refusal " + code);
}
static void RejectLock(Action test, string code)
{
    try { test(); }
    catch (HardwareBindingLockException e)
    {
        Check(e.Code == code, $"lock diagnostic: expected {code}, got {e.Code}");
        return;
    }
    throw new Exception("P01 expected lock refusal " + code);
}
static string Change(string json, Action<JsonObject> edit)
{
    var root = JsonNode.Parse(json)!.AsObject();
    edit(root);
    return root.ToJsonString();
}
static JsonObject Hardware(JsonObject root, int index = 0) =>
    root["bindings"]!.AsArray()[index]!["hardware"]!.AsObject();

var input = File.ReadAllText("tests/CircuitWeave.P01.Bindings.Schema/fixtures/v03-full.json");
var doc = HardwareManifestCodec.ParseV03(input);
Check(doc.SchemaVersion == HardwareManifestCodec.SchemaVersionV03, "v0.3 discriminator");
Check(doc.Bindings.Count == 3, "all kinds present");
Check(doc.Bindings[0].Hardware.Memory!.Ports.Count == 2, "two priority-sensitive memory ports");
Check(doc.Bindings[0].Hardware.Channels.Count == 1, "handshake channel included");
Check(doc.Bindings[1].Hardware.Clock!.Edge == "falling", "falling edge retained");
Check(doc.Bindings[1].Hardware.Reset!.Kind == "asynchronous", "async reset retained");
Check(doc.Bindings[0].Hardware.Faults.Mode == "flag", "explicit faults retained");
Check(HardwareManifestCodec.ParseVersioned(input).V03 is not null, "versioned v0.3 parse");
var canonical = HardwareManifestCodec.CanonicalJsonV03(doc);
var digest = HardwareManifestCodec.Sha256V03(doc);
Check(canonical == HardwareManifestCodec.CanonicalJsonV03(HardwareManifestCodec.ParseV03(canonical)),
    "byte-exact v0.3 canonical replay");
Check(digest == HardwareManifestCodec.Sha256V03(HardwareManifestCodec.ParseV03(canonical)),
    "v0.3 SHA-256 replay");
Check(digest.Length == 64, "manifest digest sha256");

var reversedBindingOrder = Change(input, root =>
{
    var a = root["bindings"]!.AsArray();
    root["bindings"] = new JsonArray(a.Reverse().Select(x => x!.DeepClone()).ToArray());
});
Check(digest == HardwareManifestCodec.Sha256V03(HardwareManifestCodec.ParseV03(reversedBindingOrder)),
    "binding identity sort is deterministic");
var reversedRootKeys = Change(input, root =>
{
    var old = root.Select(x => new KeyValuePair<string, JsonNode?>(x.Key, x.Value?.DeepClone()))
        .Reverse().ToArray();
    root.Clear();
    foreach (var (key, value) in old) root.Add(key, value);
});
Check(digest == HardwareManifestCodec.Sha256V03(HardwareManifestCodec.ParseV03(reversedRootKeys)),
    "JSON object key order is immaterial");

var reorderedMemoryPorts = Change(input, root =>
{
    var memory = Hardware(root)["memory"]!["ports"]!.AsArray();
    Hardware(root)["memory"]!["ports"] = new JsonArray(memory.Reverse().Select(x => x!.DeepClone()).ToArray());
});
Check(digest != HardwareManifestCodec.Sha256V03(HardwareManifestCodec.ParseV03(reorderedMemoryPorts)),
    "firstPortWins priority order is digest-sensitive");
var reorderedPayload = Change(input, root =>
{
    var payload = Hardware(root)["channels"]!.AsArray()[0]!["payloadPorts"]!.AsArray();
    var first = payload[0]!.GetValue<string>();
    payload[0] = payload[1]!.GetValue<string>();
    payload[1] = first;
});
Check(digest != HardwareManifestCodec.Sha256V03(HardwareManifestCodec.ParseV03(reorderedPayload)),
    "payload order is digest-sensitive");

RejectManifest(() => HardwareManifestCodec.ParseV03(input.Replace(
    "\"schemaVersion\":", "\"schemaVersion\":\"hwbindings/v0.3\",\"schemaVersion\":")),
    HardwareManifestDiagnosticCodes.DuplicateField);
RejectManifest(() => HardwareManifestCodec.ParseV03(input.Replace(
    "\"schemaVersion\":", "\"SchemaVersion\":\"hwbindings/v0.3\",\"schemaVersion\":")),
    HardwareManifestDiagnosticCodes.DuplicateField);
RejectManifest(() => HardwareManifestCodec.ParseV03(input.Replace(
    "\"schemaVersion\":", "\"SchemaVersion\":")),
    HardwareManifestDiagnosticCodes.UnknownField);
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
    r.AsObject().Remove("schemaVersion"))), HardwareManifestDiagnosticCodes.InvalidValue);
RejectManifest(() => HardwareManifestCodec.ParseVersioned(Change(input, r =>
    r["schemaVersion"] = "hwbindings/v0.4")), "HWB0001");
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
    Hardware(r).Remove("clock"))), HardwareManifestDiagnosticCodes.InvalidValue);
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
    Hardware(r).Remove("reset"))), HardwareManifestDiagnosticCodes.InvalidValue);
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
    Hardware(r)["memory"]!["readDuringWrite"] = "undefined")), HardwareManifestDiagnosticCodes.InvalidValue);
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
    Hardware(r)["memory"]!["ports"]!.AsArray()[0]!.AsObject().Remove("writeEnablePort"))),
    HardwareManifestDiagnosticCodes.InvalidValue);
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
    Hardware(r)["ports"]!.AsArray()[3]!["width"] = 7)), HardwareManifestDiagnosticCodes.InvalidValue);
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
    Hardware(r)["ports"]!.AsArray()[3]!["name"] = "CLK")), HardwareManifestDiagnosticCodes.InvalidValue);
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
    Hardware(r)["ports"]!.AsArray()[0]!["fourState"] = "false")), HardwareManifestDiagnosticCodes.InvalidValue);
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
    Hardware(r)["channels"]!.AsArray()[0]!["ordering"] = "unspecified")), HardwareManifestDiagnosticCodes.InvalidValue);
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
    Hardware(r)["faults"]!["faultPort"] = null)), HardwareManifestDiagnosticCodes.InvalidValue);
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
    Hardware(r)["inventedDefault"] = 42)), HardwareManifestDiagnosticCodes.UnknownField);
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
{
    r["bindings"]!.AsArray()[0]!["status"] = "verified";
    r["bindings"]!.AsArray()[0]!["evidence"] = new JsonArray();
})), HardwareManifestDiagnosticCodes.InvalidValue);
RejectManifest(() => HardwareManifestCodec.DowngradeV03(doc),
    HardwareManifestDiagnosticCodes.LossyDowngrade);

var authoring = HardwareBindingLockCodec.CreateAuthoringV03(doc);
Check(authoring.SchemaVersion == "hwbindings.lock/v0.2" && authoring.Qualification == "unqualified",
    "unqualified authoring-lock discriminator");
var lockJson = HardwareBindingLockCodec.CanonicalJsonV03(authoring);
var lockDigest = HardwareBindingLockCodec.Sha256V03(authoring);
var roundTrip = HardwareBindingLockCodec.ParseAuthoringV03(lockJson);
Check(lockJson == HardwareBindingLockCodec.CanonicalJsonV03(roundTrip), "canonical lock replay");
Check(lockDigest == HardwareBindingLockCodec.Sha256V03(roundTrip), "lock hash replay");
Check(HardwareBindingLockCodec.ParseVersioned(lockJson).V02 is not null, "versioned lock parse");
HardwareBindingLockCodec.RequireCurrentV03(authoring, doc);
RejectLock(() => HardwareBindingLockCodec.RequireCurrentV03(authoring,
    HardwareManifestCodec.ParseV03(reorderedMemoryPorts)), HardwareBindingLockDiagnosticCodes.StaleLock);
RejectLock(() => HardwareBindingLockCodec.ParseAuthoringV03(Change(lockJson, r =>
    r["qualification"] = "verified")), HardwareBindingLockDiagnosticCodes.InvalidLock);
RejectLock(() => HardwareBindingLockCodec.ParseAuthoringV03(Change(lockJson, r =>
    r["schemaVersion"] = "hwbindings.lock/v0.1")), HardwareBindingLockDiagnosticCodes.InvalidLock);
RejectLock(() => HardwareBindingLockCodec.ParseAuthoringV03(Change(lockJson, r =>
    r["bindings"]!.AsArray()[0]!["hardwareDigest"] = "invalid")), HardwareBindingLockDiagnosticCodes.InvalidLock);
RejectLock(() => HardwareBindingLockCodec.ParseAuthoringV03(lockJson.Replace(
    "\"manifestDigest\":", "\"manifestDigest\":\""+ new string('a',64) +"\",\"manifestDigest\":")),
    HardwareBindingLockDiagnosticCodes.InvalidLock);
RejectLock(() => HardwareBindingLockCodec.ParseAuthoringV03(Change(lockJson, r =>
    r["bogus"] = "field")), HardwareBindingLockDiagnosticCodes.InvalidLock);

var legacy = HardwareManifestCodec.LoadFile("samples/HybridCPU/bindings.v0.2.json");
var legacyCanonical = HardwareManifestCodec.CanonicalJson(legacy);
Check(HardwareManifestCodec.ParseVersioned(legacyCanonical).V02 is not null, "legacy v0.2 dispatch");
Check(legacyCanonical == HardwareManifestCodec.CanonicalJson(HardwareManifestCodec.Parse(legacyCanonical)),
    "v0.2 canonical fixture replay unchanged");
Check(HardwareManifestCodec.Sha256(legacy) ==
      HardwareManifestCodec.Sha256(HardwareManifestCodec.Parse(legacyCanonical)), "v0.2 SHA stable");


// Post-merge regression: every v0.3 sub-object must classify case-folded keys
// as HWB0102, including objects validated through the frozen v0.2 grammar.
RejectManifest(() => HardwareManifestCodec.ParseV03(input.Replace(
    "\"sdkPin\":", "\"SdkPin\":\"bogus\",\"sdkPin\":")),
    HardwareManifestDiagnosticCodes.DuplicateField);
RejectManifest(() => HardwareManifestCodec.ParseV03(input.Replace(
    "\"repository\":", "\"Repository\":\"bogus\",\"repository\":")),
    HardwareManifestDiagnosticCodes.DuplicateField);
RejectManifest(() => HardwareManifestCodec.ParseV03(input.Replace(
    "\"languageProfile\":", "\"LanguageProfile\":\"bogus\",\"languageProfile\":")),
    HardwareManifestDiagnosticCodes.DuplicateField);
RejectManifest(() => HardwareManifestCodec.ParseV03(input.Replace(
    "\"componentType\":", "\"ComponentType\":\"bogus\",\"componentType\":")),
    HardwareManifestDiagnosticCodes.DuplicateField);
var evidenceFixture = Change(input, r =>
{
    r["bindings"]!.AsArray()[0]!["evidence"] = new JsonArray(new JsonObject
    {
        ["evidenceId"] = "fixture-only",
        ["digest"] = new string('a', 64),
        ["level"] = "syntax-only"
    });
});
RejectManifest(() => HardwareManifestCodec.ParseV03(evidenceFixture.Replace(
    "\"evidenceId\":", "\"EvidenceId\":\"bogus\",\"evidenceId\":")),
    HardwareManifestDiagnosticCodes.DuplicateField);

// A later conflicting schemaVersion must be classified as a duplicate even
// when generic version dispatch would otherwise see only the last value.
RejectManifest(() => HardwareManifestCodec.ParseVersioned(input.Replace(
    "\"schemaVersion\": \"hwbindings/v0.3\",",
    "\"schemaVersion\": \"hwbindings/v0.3\", \"schemaVersion\": \"hwbindings/v9\",")),
    HardwareManifestDiagnosticCodes.DuplicateField);

// Strict UTF-8 file intake and version discrimination without downcasting.
// Legacy LoadFile remains v0.2-only; the v0.3 loader is intentionally additive.
var tempManifest = Path.GetTempFileName();
try
{
    File.WriteAllText(tempManifest, input);
    Check(HardwareManifestCodec.LoadFileVersioned(tempManifest).V03 is not null,
        "versioned v0.3 file loader");
    Check(HardwareManifestCodec.LoadFileV03(tempManifest).Bindings.Count == doc.Bindings.Count,
        "typed v0.3 file loader");
    Check(HardwareManifestCodec.LoadFileVersioned(
        "samples/HybridCPU/bindings.v0.2.json").V02 is not null,
        "v0.2 versioned file path");
    RejectManifest(() => HardwareManifestCodec.LoadFileV03(
        "samples/HybridCPU/bindings.v0.2.json"), HardwareBindingDiagnosticCodes.UnknownSchema);
    File.WriteAllBytes(tempManifest, [0xEF, 0xBB, 0xBF, 0x7B, 0x7D]);
    RejectManifest(() => HardwareManifestCodec.LoadFileVersioned(tempManifest),
        HardwareManifestDiagnosticCodes.InvalidJson);
    File.WriteAllBytes(tempManifest, [0xff, 0xfe, 0xff]);
    RejectManifest(() => HardwareManifestCodec.LoadFileVersioned(tempManifest),
        HardwareManifestDiagnosticCodes.UnreadableInput);
    File.WriteAllBytes(tempManifest, new byte[4 * 1024 * 1024 + 1]);
    RejectManifest(() => HardwareManifestCodec.LoadFileVersioned(tempManifest),
        HardwareManifestDiagnosticCodes.InvalidValue);
}
finally
{
    File.Delete(tempManifest);
}
RejectManifest(() => HardwareManifestCodec.ParseV03(input + "\uD800"),
    HardwareManifestDiagnosticCodes.InvalidJson);
RejectManifest(() => HardwareManifestCodec.ParseVersioned(new string(' ', 4 * 1024 * 1024 + 1)),
    HardwareManifestDiagnosticCodes.InvalidValue);

// Checked arithmetic must never silently discard the explicit overflow fault.
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
{
    var fault = Hardware(r, 1)["faults"]!.AsObject();
    fault["mode"] = "none";
    fault["codes"] = new JsonArray();
    fault.Remove("faultPort");
})), HardwareManifestDiagnosticCodes.InvalidValue);
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
    Hardware(r, 1)["faults"]!["codes"] = new JsonArray("otherFault"))),
    HardwareManifestDiagnosticCodes.InvalidValue);

// Post-merge lock integrity: valid-looking, 64-hex mutations must not parse.
// Even without a source manifest, the embedded entries and aggregate contract
// digest have to be internally consistent (this is NOT a cryptographic signature).
var changedHardwareDigest = Change(lockJson, r =>
    r["bindings"]!.AsArray()[0]!["hardwareDigest"] = new string('f', 64));
RejectLock(() => HardwareBindingLockCodec.ParseAuthoringV03(changedHardwareDigest),
    HardwareBindingLockDiagnosticCodes.InvalidLock);
var changedRevision = Change(lockJson, r =>
    r["bindings"]!.AsArray()[0]!["revision"] = 42);
RejectLock(() => HardwareBindingLockCodec.ParseAuthoringV03(changedRevision),
    HardwareBindingLockDiagnosticCodes.InvalidLock);
RejectLock(() => HardwareBindingLockCodec.CanonicalJsonV03(authoring with
{
    Bindings = authoring.Bindings.Select((entry, i) =>
        i == 0 ? entry with { HardwareDigest = new string('e', 64) } : entry).ToArray()
}), HardwareBindingLockDiagnosticCodes.InvalidLock);
RejectLock(() => HardwareBindingLockCodec.ParseVersioned(new string(' ', 4 * 1024 * 1024 + 1)),
    HardwareBindingLockDiagnosticCodes.InvalidLock);
RejectLock(() => HardwareBindingLockCodec.ParseAuthoringV03(lockJson + "\uD800"),
    HardwareBindingLockDiagnosticCodes.InvalidLock);
var reorderedLocks = Change(lockJson, r =>
{
    var entries = r["bindings"]!.AsArray();
    r["bindings"] = new JsonArray(entries.Reverse().Select(x => x!.DeepClone()).ToArray());
});
Check(lockJson == HardwareBindingLockCodec.CanonicalJsonV03(
    HardwareBindingLockCodec.ParseAuthoringV03(reorderedLocks)),
    "authoring lock entry order remains canonical");

// JSON Schema now rejects exact duplicate channel payload values as the parser does.
RejectManifest(() => HardwareManifestCodec.ParseV03(Change(input, r =>
{
    var payloads = Hardware(r)["channels"]!.AsArray()[0]!["payloadPorts"]!.AsArray();
    payloads.Add(payloads[0]!.GetValue<string>());
})), HardwareManifestDiagnosticCodes.InvalidValue);

Console.WriteLine("P01 PASS: v0.2 replay; v0.3 shape/semantics; 19+ refusals; memory/channel ordering; unqualified lock. No evidence authority.");
