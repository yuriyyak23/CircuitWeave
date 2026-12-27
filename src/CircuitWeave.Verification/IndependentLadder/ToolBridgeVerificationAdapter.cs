using System.Text;
using System.Text.Json;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>
/// CW-INT-11 bounded scalar transport. Delegates ALL execution to the existing
/// ToolBridge; neither this adapter nor Verification starts subprocesses.
/// A transport receipt is NOT proof: P06 checks vector pairs and requires an
/// independent stage attestation for formal/equivalence. CW-INT-14 must qualify
/// the host before a native bridge may be registered for production.
/// </summary>
public sealed class ToolBridgeVerificationAdapter :
    IIndependentRtlSimulator, IIndependentVerificationTool
{
    private readonly IHardwareToolBridge _bridge;
    private readonly IReadOnlyDictionary<VerificationStage, string> _toolIds;
    private readonly IReadOnlyDictionary<VerificationStage, IReadOnlyList<string>> _outputs;
    private readonly TimeSpan _timeout;

    public ToolBridgeVerificationAdapter(IHardwareToolBridge bridge,
        IReadOnlyDictionary<VerificationStage, string> toolIds,
        IReadOnlyDictionary<VerificationStage, IReadOnlyList<string>> outputs,
        TimeSpan? timeout = null)
    {
        _bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
        _toolIds = toolIds ?? throw new ArgumentNullException(nameof(toolIds));
        _outputs = outputs ?? throw new ArgumentNullException(nameof(outputs));
        _timeout = timeout ?? TimeSpan.FromSeconds(60);
        if (_timeout < TimeSpan.FromMilliseconds(100) ||
            _timeout > TimeSpan.FromMinutes(5) ||
            _toolIds.Any(p => !Enum.IsDefined(p.Key) ||
                string.IsNullOrWhiteSpace(p.Value) || p.Value.Length > 128 ||
                p.Value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.'))))
            throw new ArgumentException("Unbounded timeout or invalid registered tool ID.");
    }

    Task<VerificationToolRun> IIndependentRtlSimulator.RunAsync(
        VerificationMaterial material, string rtlDirectory, CancellationToken ct) =>
        ExecuteAsync(VerificationStage.RtlSimulation, material, rtlDirectory, ct);

    Task<VerificationToolRun> IIndependentVerificationTool.RunAsync(
        VerificationStage stage, VerificationMaterial material,
        string rtlDirectory, CancellationToken ct) =>
        ExecuteAsync(stage, material, rtlDirectory, ct);

    private async Task<VerificationToolRun> ExecuteAsync(VerificationStage stage,
        VerificationMaterial material, string rtlDirectory, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (material is null || !_toolIds.TryGetValue(stage, out string? toolId) ||
            !_outputs.TryGetValue(stage, out IReadOnlyList<string>? outputs) ||
            outputs is null || outputs.Count is < 1 or > 128 ||
            outputs.Distinct(StringComparer.Ordinal).Count() != outputs.Count)
            throw new VerificationRefusal("HWV1101", "No approved tool mapping or unique artifact inventory.");

        VerificationToolPin? pin = stage == VerificationStage.RtlSimulation
            ? material.SimulatorTool
            : material.StageTools.TryGetValue(stage, out VerificationToolPin? stagePin)
                ? stagePin : null;
        if (pin is null || pin.Arguments is null || pin.Arguments.Count > 128 ||
            pin.Arguments.Any(a => a is null || a.Length > 8192) ||
            string.IsNullOrWhiteSpace(pin.Version) ||
            !ImmutableVerificationEvidence.IsSha256(pin.Sha256) ||
            pin.ExactCommandLine != ImmutableVerificationEvidence.CanonicalCommand(pin) ||
            ImmutableVerificationEvidence.ReadPinnedFile(pin.ExecutablePath, cancellationToken: ct) != pin.Sha256)
            throw new VerificationRefusal("HWV1102", "Executable, version or exact argv pin is stale.");

        // This bridge protocol is intentionally an explicit flat scalar filelist.
        // No hidden stdin, shell redirection or implicit file discovery is supported.
        if (material.RtlFiles is null || material.RtlFiles.Count != 1 ||
            !pin.Arguments.Contains(material.RtlFiles[0].RelativePath, StringComparer.Ordinal))
            throw new VerificationRefusal("HWV1103", "Exact scalar RTL filelist is not named in argv.");
        string rtlBefore = ImmutableVerificationEvidence.HashFiles(rtlDirectory, material.RtlFiles, cancellationToken: ct);

        string? vectorSha = null;
        if (stage == VerificationStage.RtlSimulation)
        {
            string? relative = material.VectorFileRelativePath;
            if (string.IsNullOrWhiteSpace(relative) ||
                material.RtlFiles.Any(f => f.RelativePath == relative) ||
                !pin.Arguments.Contains(relative, StringComparer.Ordinal) ||
                material.Vectors is null || material.Vectors.Count is < 1 or > 4096)
                throw new VerificationRefusal("HWV1104", "Explicit complete vector fixture required.");
            string file = ImmutableVerificationEvidence.ResolveConfined(rtlDirectory, relative);
            string supplied = ImmutableVerificationEvidence.ReadBoundedUtf8Text(file, cancellationToken: ct);
            if (supplied != JsonSerializer.Serialize(material.Vectors))
                throw new VerificationRefusal("HWV1104", "Vector file is not the exact frozen material.");
            vectorSha = ImmutableVerificationEvidence.HashText(supplied);
            if (material.ExpectedVectorPayloadSha256 is not null &&
                vectorSha != material.ExpectedVectorPayloadSha256)
                throw new VerificationRefusal("HWV1104",
                    "Vector snapshot differs from the independent material digest.");
            if (material.FrozenRtlDirectory is not null)
            {
                // CW-INT-10 captures an immutable input inventory. Without a
                // matching frozen snapshot pin, matching a mutable vector list
                // is insufficient evidence that these are the approved stimuli.
                if (Path.GetFullPath(rtlDirectory) !=
                        Path.GetFullPath(material.FrozenRtlDirectory) ||
                    !material.FrozenInputPins.Any(pin =>
                        pin.AbsolutePath == Path.GetFullPath(file) &&
                        pin.Sha256 == vectorSha))
                    throw new VerificationRefusal("HWV1104",
                        "Vector input is not in the qualified frozen material inventory.");
            }
        }
        else if (stage is VerificationStage.BoundedFormal or VerificationStage.RtlEquivalence)
        {
            VerificationRequirement? required = material.Requirements.SingleOrDefault(r => r.Stage == stage);
            if (required is null || !required.Mandatory ||
                string.IsNullOrWhiteSpace(required.Bound) ||
                string.IsNullOrWhiteSpace(required.CoverageScope))
                throw new VerificationRefusal("HWV1105", "Formal/equivalence scope and bound absent.");
        }
        else
            throw new VerificationRefusal("HWV1105", "Unqualified non-scalar tool stage.");

        // Never delete preexisting artifacts: deletion permits stale-output and
        // symlink replay races. The approved job must have a fresh output inventory.
        foreach (string relative in outputs)
        {
            if (material.RtlFiles.Any(f => f.RelativePath == relative) ||
                relative == material.VectorFileRelativePath)
                throw new VerificationRefusal("HWV1106", "Output aliases pinned input.");
            string file = ImmutableVerificationEvidence.ResolveConfined(rtlDirectory, relative);
            if (File.Exists(file) || Directory.Exists(file) ||
                new FileInfo(file).LinkTarget is not null ||
                new DirectoryInfo(file).LinkTarget is not null)
                throw new VerificationRefusal("HWV1106", "Output already exists or is linked before invocation.");
        }

        // ToolBridge is the ONLY process owner, enforcing its own versioned pins,
        // timeout/cancellation, bounded stdout/stderr and process-tree termination.
        ToolInvocationResult result;
        try
        {
            result = await _bridge.InvokeAsync(
                new ToolInvocation(toolId, pin.Arguments.ToArray(),
                    Path.GetFullPath(rtlDirectory), _timeout, 262_144),
                ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (TimeoutException)
        {
            throw new VerificationRefusal("HWV1107", "Approved ToolBridge deadline exceeded.");
        }
        catch (OperationCanceledException)
        {
            throw new VerificationRefusal("HWV1107", "Transport cancelled outside caller request.");
        }
        catch (ToolBridgeRefusalException)
        {
            throw new VerificationRefusal("HWV1107", "Approved ToolBridge refused execution.");
        }
        catch (ToolPinMismatchException)
        {
            throw new VerificationRefusal("HWV1102", "Registered ToolBridge pin mismatch.");
        }
        catch (UnregisteredToolException)
        {
            throw new VerificationRefusal("HWV1102", "Registered ToolBridge tool missing.");
        }

        if (result is null || result.Audit is null ||
            result.ToolId != toolId || result.ExecutableSha256 != pin.Sha256 ||
            result.ExitCode != 0 || result.OutputTruncated ||
            string.IsNullOrEmpty(result.StandardOutput) ||
            result.StandardOutput.Length > 262_144 ||
            result.StandardError is null || result.StandardError.Length > 262_144 ||
            result.Audit.ToolId != toolId ||
            result.Audit.ExecutableSha256 != pin.Sha256 ||
            result.Audit.ExitCode != result.ExitCode ||
            result.Audit.OutputTruncated ||
            result.Audit.DiagnosticCode != ToolBridgeDiagnosticCodes.Success ||
            !ImmutableVerificationEvidence.IsSha256(result.Audit.InputSha256) ||
            result.Audit.StdoutSha256 !=
                ImmutableVerificationEvidence.HashText(result.StandardOutput) ||
            result.Audit.StderrSha256 !=
                ImmutableVerificationEvidence.HashText(result.StandardError))
            throw new VerificationRefusal("HWV1108", "ToolBridge invocation/audit/output inconsistent.");

        byte[] payload;
        try { payload = new UTF8Encoding(false, true).GetBytes(result.StandardOutput); }
        catch (EncoderFallbackException)
        {
            throw new VerificationRefusal("HWV1108", "Tool stdout is not strict UTF-8.");
        }
        if (payload.Length is 0 or > 1_048_576 ||
            ImmutableVerificationEvidence.HashFiles(rtlDirectory, material.RtlFiles, cancellationToken: ct) != rtlBefore ||
            ImmutableVerificationEvidence.ReadPinnedFile(pin.ExecutablePath, cancellationToken: ct) != pin.Sha256)
            throw new VerificationRefusal("HWV1109", "RTL/tool changed or output size exceeded.");
        if (vectorSha is not null)
        {
            string file = ImmutableVerificationEvidence.ResolveConfined(rtlDirectory,
                material.VectorFileRelativePath!);
            if (ImmutableVerificationEvidence.ReadPinnedFile(file, cancellationToken: ct) != vectorSha)
                throw new VerificationRefusal("HWV1109", "Vector fixture mutated during execution.");
        }

        VerificationRtlFile[] retained = outputs.Select(relative =>
        {
            string file = ImmutableVerificationEvidence.ResolveConfined(rtlDirectory, relative);
            return new VerificationRtlFile(relative, ImmutableVerificationEvidence.ReadPinnedFile(file, cancellationToken: ct));
        }).ToArray();
        return new VerificationToolRun(pin.Sha256, pin.Version, pin.ExactCommandLine,
            result.ExitCode, payload, ImmutableVerificationEvidence.Sha256(payload),
            Array.AsReadOnly(retained))
        {
            TransportAuditSha256 = result.Audit.DeterministicDigest,
            StandardErrorSha256 = ImmutableVerificationEvidence.HashText(result.StandardError),
            StimulusSha256 = vectorSha
        };
    }
}
