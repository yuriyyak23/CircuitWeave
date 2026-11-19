using System.Security.Cryptography;
using CircuitWeave.Contracts;
using CircuitWeave.Orchestration;

static void Check(bool condition, string why)
{
    if (!condition) throw new InvalidOperationException("CW-INT-05: " + why);
}

static void Refuses(Action action, string why)
{
    bool refused = false;
    try { action(); }
    catch (Exception ex) when (ex is InvalidOperationException or IOException or
        UnauthorizedAccessException or ArgumentException) { refused = true; }
    Check(refused, why);
}

static string Sha(byte[] bytes) =>
    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

const string a = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
const string b = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
const string c = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
HardwareBuildReceiptCodec.AssertStageOrdering();
Check(Enum.GetValues<CompilationStage>().Length == 7 &&
    (int)CompilationStage.BindingAuthorization == 0 &&
    (int)CompilationStage.EvidencePromotion == 6, "P08 enum ordinal regression");
var stages = Enum.GetValues<CompilationStage>()
    .Select(s => new CompilationStageRecord(s, CompilationStageStatus.NotRun,
        "Explicitly not run; no evidence.")).ToArray();
var toolchain = new HwToolchainIdentity("11.0.100-rc.2.26504.105", "15.0", "hwp-scalar-v1", "circt");
string parent = Path.Combine(Path.GetTempPath(), "cw-int05-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(parent);
try
{
    var factory = new HardwareBuildSessionFactory();
    var session = factory.Create(parent, toolchain, a, b, c);
    Check(session.OwnedReceiptSha256 is { Length: 64 } &&
        session.WorkspaceRoot.StartsWith(parent + Path.DirectorySeparatorChar,
            StringComparison.Ordinal), "new owned leaf and pinned receipt");
    session.Validate();
    string marker = Path.Combine(session.WorkspaceRoot, ".cw-int05-session.json");
    byte[] original = File.ReadAllBytes(marker);
    Check(Sha(original) == session.OwnedReceiptSha256, "actual marker bytes SHA-256");
    Refuses(() => (session with { SourceInputsDigest = b }).Validate(),
        "mutated source pin must be rejected");
    Refuses(() => (session with { BindingsLockDigest = c }).Validate(),
        "mutated lock pin must be rejected");
    Refuses(() => (session with { HardwareTargetDigest = a }).Validate(),
        "mutated target pin must be rejected");
    Refuses(() => (session with { Toolchain = toolchain with { BackendId = "wrong" } }).Validate(),
        "mutated tool pin must be rejected");

    File.WriteAllText(marker, "tampered");
    Refuses(session.Validate, "session receipt mutation must fail");
    File.WriteAllBytes(marker, original);
    session.Validate();

    HardwareBuildReceipt first = HardwareBuildReceiptCodec.Publish(session, "candidate", stages, false);
    HardwareBuildReceipt replay = HardwareBuildReceiptCodec.Publish(session, "candidate", stages, false);
    Check(first.ReceiptSha256 == replay.ReceiptSha256 && first.Path == replay.Path &&
        first.TerminalState == "Blocked", "byte-identical replay must remain blocked");
    Check(Sha(File.ReadAllBytes(first.Path)) == first.ReceiptSha256,
        "receipt SHA equals actual bytes");
    // CW-INT-05 post-merge: reopening requires the original EXTERNAL marker pin.
    HardwareBuildSession restored = HardwareBuildSessionFactory.OpenPinned(
        session.WorkspaceRoot, session.OwnedReceiptSha256!);
    Check(restored == session, "reopened session must match exact owned pins");
    Refuses(() => HardwareBuildSessionFactory.OpenPinned(session.WorkspaceRoot, b),
        "marker hash from untrusted workspace must not be accepted");
    Refuses(() => HardwareBuildSessionFactory.OpenPinned(
        Path.Combine(parent, ".."), session.OwnedReceiptSha256!),
        "noncanonical resume workspace must be rejected");

    HardwareBuildReplayAssessment same = HardwareBuildReplayInspector.Inspect(
        restored, first.ReceiptSha256, a, b, c, toolchain);
    Check(same.Status == HardwareBuildReplayStatus.RequiresExecution &&
        same.InvalidatedInputs.Count == 0 &&
        same.StagesRequiringExecution.SequenceEqual(Enum.GetValues<CompilationStage>()) &&
        same.RecordedTerminalState == "Blocked",
        "matching observations NEVER authorize a cached verification/RTL pass");

    var allChanged = HardwareBuildReplayInspector.Inspect(
        restored, first.ReceiptSha256, b, c, a,
        toolchain with { BackendId = "different" });
    Check(allChanged.Status == HardwareBuildReplayStatus.InputsInvalidated &&
        allChanged.InvalidatedInputs.SequenceEqual(
            new[] { "sourceInputs", "bindingsLock", "target", "toolchain" }) &&
        allChanged.StagesRequiringExecution.Count == Enum.GetValues<CompilationStage>().Length,
        "source/lock/target/tool mutations must invalidate entire evidence DAG");
    Check(HardwareBuildReplayInspector.Inspect(restored, first.ReceiptSha256, a, b, c,
        toolchain with { CirctVersion = "different" }).InvalidatedInputs.SequenceEqual(
            new[] { "toolchain" }),
        "native/tool version mutation must invalidate replay");
    Refuses(() => HardwareBuildReplayInspector.Inspect(restored, b, a, b, c, toolchain),
        "wrong external stage pin must fail closed");
    Refuses(() => HardwareBuildReplayInspector.Inspect(restored, first.ReceiptSha256,
        "invalid", b, c, toolchain), "invalid current digests must fail closed");

    byte[] originalReceipt = File.ReadAllBytes(first.Path);
    File.WriteAllText(first.Path, "forged\\n");
    Refuses(() => HardwareBuildReplayInspector.Inspect(restored, first.ReceiptSha256,
        a, b, c, toolchain), "altered stage bytes must be detected");
    File.WriteAllBytes(first.Path, originalReceipt);
    Check(HardwareBuildReplayInspector.Inspect(restored, first.ReceiptSha256,
        a, b, c, toolchain).Status == HardwareBuildReplayStatus.RequiresExecution,
        "restored exact stage bytes remain observation only");

    string alteredOrdinal = System.Text.Encoding.UTF8.GetString(originalReceipt)
        .Replace("\"ordinal\":0", "\"ordinal\":1", StringComparison.Ordinal);
    Check(alteredOrdinal != System.Text.Encoding.UTF8.GetString(originalReceipt),
        "stage mutation fixture must change the actual ordinal");
    string alteredSha = Sha(System.Text.Encoding.UTF8.GetBytes(alteredOrdinal));
    File.WriteAllText(Path.Combine(session.WorkspaceRoot, "stage-" + alteredSha + ".json"),
        alteredOrdinal);
    Refuses(() => HardwareBuildReplayInspector.Inspect(restored, alteredSha,
        a, b, c, toolchain),
        "even correctly content-hashed forged stage ordinal must be refused");
    var excessiveExplanation = stages.Select((stage, i) => i == 0 ?
        stage with { Message = new string('X', 8193) } : stage).ToArray();
    Refuses(() => HardwareBuildReceiptCodec.Publish(session, "candidate",
        excessiveExplanation, false),
        "writer must refuse oversized messages incompatible with replay inspection");

    // A hostile caller can label all seven stages Completed in an *observation*.
    // It MUST NOT be accepted as fresh evidence by the replay API.
    var syntheticStages = Enum.GetValues<CompilationStage>()
        .Select(s => new CompilationStageRecord(s, CompilationStageStatus.Completed,
            "Synthetic test metadata only; NO independent tool executed.")).ToArray();
    var forgedAccepted = HardwareBuildReceiptCodec.Publish(
        session, "accepted", syntheticStages, true);
    var untrustedReplay = HardwareBuildReplayInspector.Inspect(
        restored, forgedAccepted.ReceiptSha256, a, b, c, toolchain);
    Check(untrustedReplay.RecordedTerminalState == "AcceptedByCoordinator" &&
        untrustedReplay.Status == HardwareBuildReplayStatus.RequiresExecution &&
        untrustedReplay.StagesRequiringExecution.Count == 7,
        "fake Accepted observation must not grant replay/verification authority");

    Refuses(() => HardwareBuildReceiptCodec.Publish(session, "candidate", stages, true),
        "fake accepted candidate must fail");
    Refuses(() => HardwareBuildReceiptCodec.Publish(session, "accepted", stages, true),
        "accepted without independent stage receipts must fail");
    Refuses(() => HardwareBuildReceiptCodec.Publish(session, "candidate", stages.Reverse().ToArray(), false),
        "stage reordering/index mutation must fail");
    Refuses(() => HardwareBuildReceiptCodec.Publish(session, "candidate",
        stages.Select(x => x.Stage == CompilationStage.EvidencePromotion ?
            x with { Status = CompilationStageStatus.Completed } : x).ToArray(), false),
        "candidate evidence promotion must fail");
    Refuses(() => HardwareBuildSessionFactory.DeleteEmptyOwnedSession(session),
        "workspace with output must not be recursively cleaned");
    File.WriteAllText(first.Path, "mutated");
    Refuses(() => HardwareBuildReceiptCodec.Publish(session, "candidate", stages, false),
        "mutated existing stage receipt must fail");

    string previousFile = Path.Combine(parent, "pre-existing-output");
    File.WriteAllText(previousFile, "DO NOT TOUCH");
    var changedSource = factory.Create(parent, toolchain, b, b, c);
    var changedTarget = factory.Create(parent, toolchain, a, b, b);
    var changedTool = factory.Create(parent, toolchain with { CirctVersion = "different" }, a, b, c);
    foreach (var alternative in new[] { changedSource, changedTarget, changedTool })
    {
        var observed = HardwareBuildReceiptCodec.Publish(alternative, "candidate", stages, false);
        Check(observed.ReceiptSha256 != first.ReceiptSha256,
            "DAG/session pins must invalidate prior stage observation");
        Check(observed.TerminalState == "Blocked", "pin change never promotes evidence");
    }
    Check(File.ReadAllText(previousFile) == "DO NOT TOUCH", "pre-existing mutable output untouched");
    Refuses(() => factory.Create(Path.Combine(parent, ".."), toolchain, a, b, c),
        "noncanonical parent path must fail");
    Refuses(() => factory.Create(parent, toolchain, "invalid", b, c),
        "invalid input digest must fail");

    string link = Path.Combine(parent, "linked");
    try
    {
        Directory.CreateSymbolicLink(link, parent);
        Refuses(() => factory.Create(link, toolchain, a, b, c),
            "symlink workspace must fail");
        Refuses(() => HardwareBuildSessionFactory.RequireCanonicalDirectory(link),
            "symlink parent must fail");
        Directory.Delete(link);
        Console.WriteLine("symlink-negative: Passed");
    }
    catch (Exception ex) when (ex is UnauthorizedAccessException or PlatformNotSupportedException or IOException)
    {
        Console.WriteLine("symlink-negative: NotRun (" + ex.GetType().Name + ")");
    }
    var empty = factory.Create(parent, toolchain, a, b, c);
    HardwareBuildSessionFactory.DeleteEmptyOwnedSession(empty);
    Check(!Directory.Exists(empty.WorkspaceRoot), "safe cleanup only empty owned leaf");
    Console.WriteLine("CW-INT-05 session/receipt checks: Passed (no tool/proof execution)");
}
finally
{
    // Test-owned temporary sandbox only; production cleanup never recurses.
    Directory.Delete(parent, recursive: true);
}
