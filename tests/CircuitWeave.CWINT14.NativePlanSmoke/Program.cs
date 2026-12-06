using System.Security.Cryptography;
using System.Text;
using CircuitWeave.RoslynSandbox.Linux;

int checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + name);
    checks++;
    Console.WriteLine("PASS: " + name);
}
string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
void Refuses(Action action, string reason, string name)
{
    try { action(); }
    catch (InvalidOperationException ex) when (ex.Message.Contains("CW-NATIVE-CANDIDATE-" + reason, StringComparison.Ordinal))
    { Check(true, name); return; }
    Check(false, name + " must refuse with " + reason);
}

string root = Path.Combine(Path.GetTempPath(), "cw-native-candidate-" + Guid.NewGuid().ToString("N"));
string tools = Path.Combine(root, "tools");
string work = Path.Combine(root, "work");
Directory.CreateDirectory(tools);
Directory.CreateDirectory(work);
try
{
    string executable = Path.Combine(tools, "pinned-native-tool.fixture");
    string input = Path.Combine(work, "validated-input.bin");
    string output = Path.Combine(work, "candidate-output.bin");
    byte[] toolBytes = Encoding.UTF8.GetBytes("synthetic pinned executable bytes; never launched");
    byte[] inputBytes = Encoding.UTF8.GetBytes("exact candidate input bytes");
    await File.WriteAllBytesAsync(executable, toolBytes);
    await File.WriteAllBytesAsync(input, inputBytes);
    DateTimeOffset now = DateTimeOffset.UtcNow;
    var plan = new NativeToolExecutionPlanV1(
        NativeToolExecutionCandidateVerifierV1.PlanSchema, "run-001", "firtool-fixture",
        executable, tools, Sha(toolBytes), work, work, input, Sha(inputBytes), output,
        1024, 10_000, 2_000_000, 1L << 30, 32);
    string planSha = Sha(NativeToolExecutionCandidateVerifierV1.SerializeCanonical(plan));
    var attestation = new NativeToolIsolationAttestationV1(
        NativeToolExecutionCandidateVerifierV1.AttestationSchema, plan.RunId, planSha,
        "linux-isolation-driver-v1", new string('a', 64), 100_000, 64L << 20, 8,
        plan.MaximumOutputBytes, plan.MaximumDurationMilliseconds,
        NetworkDenied: true, InputsReadOnly: true, DescendantsContained: true,
        CleanupQuarantineAvailable: true, now.AddMinutes(-1).ToString("O"), now.AddMinutes(5).ToString("O"));
    byte[] attestationBytes = NativeToolExecutionCandidateVerifierV1.SerializeCanonical(attestation);
    string attestationSha = Sha(attestationBytes);
    var pins = new NativeToolExecutionTrustedPinsV1(attestation.DriverId,
        attestation.DriverSha256, attestationSha, string.Empty);

    NativeToolExecutionPlanValidationV1 validated =
        NativeToolExecutionCandidateVerifierV1.ValidatePlan(plan, attestationBytes, pins);
    Check(validated.PlanSha256 == planSha && validated.AttestationSha256 == attestationSha,
        "exact synthetic plan, executable, input and pinned scoped attestation validated");
    Refuses(() => NativeToolExecutionCandidateVerifierV1.ValidatePlan(plan, [], pins),
        "AttestationMissingOrOversized", "missing attestation refuses");

    var stale = attestation with
    {
        ObservedUtc = now.AddMinutes(-30).ToString("O"),
        ExpiresUtc = now.AddMinutes(-15).ToString("O")
    };
    byte[] staleBytes = NativeToolExecutionCandidateVerifierV1.SerializeCanonical(stale);
    Refuses(() => NativeToolExecutionCandidateVerifierV1.ValidatePlan(plan, staleBytes,
            pins with { AttestationSha256 = Sha(staleBytes) }),
        "AttestationStaleOrInvalid", "stale attestation refuses even when its bytes are pinned");
    var expiresBeforeMaximumPlanDuration = attestation with
    {
        ExpiresUtc = now.AddSeconds(5).ToString("O")
    };
    byte[] shortLeaseBytes = NativeToolExecutionCandidateVerifierV1.SerializeCanonical(expiresBeforeMaximumPlanDuration);
    Refuses(() => NativeToolExecutionCandidateVerifierV1.ValidatePlan(plan, shortLeaseBytes,
            pins with { AttestationSha256 = Sha(shortLeaseBytes) }),
        "AttestationStaleOrInvalid", "attestation expiry must cover maximum plan duration");
    var networkAllowed = attestation with { NetworkDenied = false };
    byte[] networkAllowedBytes = NativeToolExecutionCandidateVerifierV1.SerializeCanonical(networkAllowed);
    Refuses(() => NativeToolExecutionCandidateVerifierV1.ValidatePlan(plan, networkAllowedBytes,
            pins with { AttestationSha256 = Sha(networkAllowedBytes) }),
        "AttestationScopeOrControlsMismatch", "attestation without network denial refuses");
    Refuses(() => NativeToolExecutionCandidateVerifierV1.ValidatePlan(plan with { InputPath = executable },
            attestationBytes, pins),
        "PathEscapesBoundedRoot", "input outside the bounded work root refuses");

    await File.WriteAllBytesAsync(executable, Encoding.UTF8.GetBytes("substituted executable"));
    Refuses(() => NativeToolExecutionCandidateVerifierV1.ValidatePlan(plan, attestationBytes, pins),
        "ExecutablePinMismatch", "changed executable bytes refuse");
    await File.WriteAllBytesAsync(executable, toolBytes);

    byte[] outputBytes = [0x43, 0x57, 0x31, 0x00];
    await File.WriteAllBytesAsync(output, outputBytes);
    var receipt = new NativeToolExecutionReceiptV1(
        NativeToolExecutionCandidateVerifierV1.ReceiptSchema, plan.RunId, planSha, attestationSha,
        plan.ExecutableSha256, plan.InputSha256, Sha(outputBytes), outputBytes.Length,
        ExitCode: 0, ElapsedMilliseconds: 12, NetworkDenied: true, InputsReadOnly: true,
        DescendantsReaped: true, CleanupSucceeded: true, Status: "Completed");
    byte[] receiptBytes = NativeToolExecutionCandidateVerifierV1.SerializeCanonical(receipt);
    var receiptPins = pins with { ReceiptSha256 = Sha(receiptBytes) };
    NativeToolExecutionReceiptV1 accepted = NativeToolExecutionCandidateVerifierV1.ValidateReceipt(
        validated, receiptBytes, receiptPins);
    Check(accepted.OutputSha256 == Sha(outputBytes),
        "externally pinned receipt joins exact output bytes and run scope");

    byte[] tamperedReceipt = (byte[])receiptBytes.Clone();
    int statusIndex = Encoding.UTF8.GetString(tamperedReceipt).IndexOf("Completed", StringComparison.Ordinal);
    tamperedReceipt[statusIndex] = (byte)'X';
    Refuses(() => NativeToolExecutionCandidateVerifierV1.ValidateReceipt(validated, tamperedReceipt, receiptPins),
        "ReceiptPinMismatch", "receipt byte tamper refuses against external pin");

    byte[] excessiveOutputBytes = new byte[checked((int)plan.MaximumOutputBytes + 1)];
    await File.WriteAllBytesAsync(output, excessiveOutputBytes);
    var excessiveOutputReceipt = receipt with
    {
        OutputSha256 = Sha(excessiveOutputBytes),
        OutputBytes = excessiveOutputBytes.Length
    };
    byte[] excessiveOutputReceiptBytes = NativeToolExecutionCandidateVerifierV1.SerializeCanonical(excessiveOutputReceipt);
    Refuses(() => NativeToolExecutionCandidateVerifierV1.ValidateReceipt(validated,
            excessiveOutputReceiptBytes, receiptPins with { ReceiptSha256 = Sha(excessiveOutputReceiptBytes) }),
        "ReceiptScopeOrOutcomeMismatch", "receipt exceeding the plan output bound refuses");

    await File.WriteAllBytesAsync(output, Encoding.UTF8.GetBytes("substituted output"));
    Refuses(() => NativeToolExecutionCandidateVerifierV1.ValidateReceipt(validated, receiptBytes, receiptPins),
        "OutputSizeMismatch", "output substitution refuses against receipt size/hash");

    Console.WriteLine($"PASS CW-INT-14 bounded native plan/receipt verifier: {checks} checks; no native process launched; no RTL status promoted.");
}
finally
{
    try { Directory.Delete(root, recursive: true); } catch { }
}
