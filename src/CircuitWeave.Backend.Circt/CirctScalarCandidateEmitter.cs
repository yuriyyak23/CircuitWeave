using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CircuitWeave.Backend;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Backend.Circt;

/// <summary>
/// Candidate-only content. Neither sampled simulation nor its digests promote a
/// hardware binding or produce a HardwareBackendResult.Accepted artifact.
/// </summary>
public sealed record CirctScalarCandidateArtifacts(
    string MlirText, string MlirSha256, string SystemVerilogText,
    string SystemVerilogSha256, string CirctExecutableSha256, string ToolStderr)
{
    // All links are descriptive digests. Neither the asserted source identity nor
    // a successful native export constitutes independently verified provenance.
    public string CanonicalHwirSha256 { get; init; } = "";
    public string ScalarAdmissionSha256 { get; init; } = "";
    public string DeclaredSourceIdentitySha256 { get; init; } = "";
    public string ModuleName { get; init; } = "";
    public int CirctVersionExitCode { get; init; }
    public int CirctExportExitCode { get; init; }
    public string FirtoolVersionStdout { get; init; } = "";
    // P10 process observations are descriptive, never independent proof.
    // Materialization requires these from a real audited ToolBridge.
    public ToolAuditRecord? VersionToolAudit { get; init; }
    public ToolAuditRecord? ExportToolAudit { get; init; }
    public string TrustState => "CandidateOnly";
}

/// <summary>
/// A deliberately single-release CIRCT CLI adapter. The package archive is
/// independently SHA-256 pinned by the dedicated P00 workflow; the executable
/// is rehashed by PinnedProcessToolBridge on every invocation.
/// </summary>
public sealed class CirctScalarCandidateEmitter(IHardwareToolBridge bridge)
{
    public const string QualifiedRelease = "firtool-1.160.0";
    public const string QualifiedExecutableSha256 = ToolAuditReplay.ClockedFirtoolExecutableSha256;
    public const string QualifiedCirctOptExecutableSha256 =
        "187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e";

    /// <summary>Checks the clocked CIRCT SystemVerilog output shape.</summary>
    public static bool HasExpectedClockedModule(string systemVerilogText, string moduleName) =>
        HasExpectedModule(systemVerilogText, moduleName, true, out _, out _);

    private static bool HasExpectedModule(string text, string moduleName, bool clocked,
        out int headerCount, out int endingCount)
    {
        MatchCollection headers = Regex.Matches(text,
            @"(?m)^[ \t]*module[ \t]+([a-zA-Z_][a-zA-Z0-9_$]*)[ \t]*\(",
            RegexOptions.CultureInvariant);
        MatchCollection endings = Regex.Matches(text, @"(?m)^[ \t]*endmodule\b",
            RegexOptions.CultureInvariant);
        headerCount = headers.Count;
        endingCount = endings.Count;
        if (headerCount != 1 || endingCount != 1 || headers[0].Groups[1].Value != moduleName)
            return false;
        return !clocked || (endings[0].Index > headers[0].Index &&
            !text.Contains('\0') && !text.Contains('\uFFFD') &&
            Regex.Matches(text, @"(?m)^[ \t]*module\b", RegexOptions.CultureInvariant).Count == 1);
    }

    /// <summary>Reconstructs the clocked success audit from external pins without starting a tool.</summary>
    public static string ReplayClockedAudit(bool version, string executable, string workspace,
        string mlirSha256, string stdoutSha256, string stderrSha256) =>
        ToolAuditReplay.ClockedFirtoolSuccessDigest(version, executable, workspace,
            mlirSha256, stdoutSha256, stderrSha256);

    public Task<CirctScalarCandidateArtifacts> EmitCandidateAsync(
        HwValidatedDesign design, string workspace, string circtToolId,
        IReadOnlyDictionary<string, string>? environment = null,
        CancellationToken cancellationToken = default) =>
        EmitCoreAsync(design, workspace, circtToolId, environment, null, null, cancellationToken);

    /// <summary>Export a bounded clocked candidate using the pinned firtool release.</summary>
    public Task<CirctScalarCandidateArtifacts> EmitClockedCandidateAsync(
        HwValidatedDesign design, string workspace, string expectedHwirSha256, string expectedMlirSha256,
        CancellationToken cancellationToken = default) =>
        EmitCoreAsync(design, workspace, "firtool", null,
            expectedHwirSha256 ?? throw new ArgumentNullException(nameof(expectedHwirSha256)),
            expectedMlirSha256 ?? throw new ArgumentNullException(nameof(expectedMlirSha256)), cancellationToken);

    /// <summary>Export the pinned, registered observer for a complete guarded RAM bank.</summary>
    public Task<CirctScalarCandidateArtifacts> EmitGuardedRamProbeCandidateAsync(
        HwValidatedDesign design, string workspace, string expectedHwirSha256, string expectedProbeMlirSha256,
        int bank, int cells, CancellationToken cancellationToken = default, bool stateProbe = false, bool intentProbe = false) =>
        EmitCoreAsync(design, workspace, "firtool", null,
            expectedHwirSha256 ?? throw new ArgumentNullException(nameof(expectedHwirSha256)),
            expectedProbeMlirSha256 ?? throw new ArgumentNullException(nameof(expectedProbeMlirSha256)),
            cancellationToken, (bank, cells), stateProbe: stateProbe, intentProbe: intentProbe);

    /// <summary>Export the pinned fixed-pipeline core for an elastic candidate.</summary>
    public Task<CirctScalarCandidateArtifacts> EmitFixedPipelineCandidateAsync(
        HwValidatedDesign design, string workspace, string expectedHwirSha256, string expectedMlirSha256,
        CancellationToken cancellationToken = default) =>
        EmitCoreAsync(design, workspace, "firtool", null,
            expectedHwirSha256 ?? throw new ArgumentNullException(nameof(expectedHwirSha256)),
            expectedMlirSha256 ?? throw new ArgumentNullException(nameof(expectedMlirSha256)),
            cancellationToken, fixedPipeline: true);

    private async Task<CirctScalarCandidateArtifacts> EmitCoreAsync(
        HwValidatedDesign design, string workspace, string circtToolId,
        IReadOnlyDictionary<string, string>? environment, string? expectedHwirSha256, string? expectedMlirSha256,
        CancellationToken cancellationToken, (int Bank, int Cells)? probe = null, bool fixedPipeline = false,
        bool stateProbe = false, bool intentProbe = false)
    {
        bool clocked = expectedHwirSha256 is not null;
        ArgumentNullException.ThrowIfNull(bridge);
        ArgumentException.ThrowIfNullOrWhiteSpace(workspace);
        ArgumentException.ThrowIfNullOrWhiteSpace(circtToolId);
        cancellationToken.ThrowIfCancellationRequested();
        string expectedExecutableSha256 = circtToolId switch
        {
            "firtool" => QualifiedExecutableSha256,
            "circt-opt" => QualifiedCirctOptExecutableSha256,
            _ => throw new CirctScalarCandidateException("HWC0708",
                "Only explicitly qualified firtool or circt-opt tool IDs are supported.")
        };
        if (!OperatingSystem.IsLinux() || !Path.IsPathFullyQualified(workspace) ||
            !Directory.Exists(workspace))
            throw new CirctScalarCandidateException("HWC0705",
                "An existing absolute Linux workspace is required.");

        // Revalidated semantic HWIR is the only accepted input, never arbitrary MLIR.
        ArgumentNullException.ThrowIfNull(design);
        string profile = design.Design.Toolchain.HardwareLanguageProfile;
        if (fixedPipeline && (!clocked || probe is not null ||
            profile != CircuitWeave.Contracts.HwClockedProfiles.FixedPipeline))
            throw new CirctScalarCandidateException("HWC0710", "Expected a validated fixed-pipeline export profile.");
        if (fixedPipeline)
        {
            HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(design.Design, cancellationToken);
            if (!validation.Accepted || validation.Validated?.FixedPipeline is null ||
                validation.Validated.CanonicalDigest != design.CanonicalDigest)
                throw new CirctScalarCandidateException("HWC0710", "Fixed-pipeline metadata differs from validated HWIR.");
        }
        if (clocked && !fixedPipeline && profile is not
            ("hwp-clocked-sync-enable-v1" or CircuitWeave.Contracts.HwClockedProfiles.PerRegisterReset or CircuitWeave.Contracts.HwClockedProfiles.TransactionFsm))
            throw new CirctScalarCandidateException("HWC0710", "Unsupported clocked export profile.");
        var options = new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>());
        var clockedLowerer = new ClockedSeqCirctMlirLowerer();
        HardwareMlirModule mlir;
        if (probe is { } guardedRam)
            mlir = clockedLowerer.LowerGuardedRamProbeToMlir(design, options, guardedRam.Bank,
                guardedRam.Cells, cancellationToken, stateProbe, intentProbe);
        else if (clocked)
            mlir = clockedLowerer.LowerToMlir(design, options, cancellationToken);
        else
            mlir = new ScalarCirctMlirLowerer().LowerToMlir(design, options, cancellationToken);
        HwModule module = design.Design.Modules.Single();
        string canonicalHwirSha256;
        try
        {
            var serializer = new CanonicalHwirSerializer();
            canonicalHwirSha256 = serializer.ComputeSha256(design.Design);
            if (clocked && (bridge is not PinnedProcessToolBridge ||
                Convert.ToHexStringLower(SHA256.HashData(serializer.Serialize(design))) != expectedHwirSha256 ||
                Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(mlir.Text))) != expectedMlirSha256 ||
                mlir.ContentDigest != expectedMlirSha256))
                throw new CirctScalarCandidateException("HWC0708", "Clocked HWIR, MLIR or bridge pin mismatch.");
        }
        catch (HwCanonicalException ex)
        {
            throw new CirctScalarCandidateException("HWC0701",
                "Canonical HWIR identity was refused: " + ex.Code);
        }

        async Task<ToolInvocationResult> InvokeAsync(ToolInvocation invocation)
        {
            try
            {
                return await bridge.InvokeAsync(invocation, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (ToolPinMismatchException ex)
            {
                throw new CirctScalarCandidateException("HWC0708",
                    "CIRCT executable changed relative to its registry pin: " + ex.Message);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException
                or TimeoutException or UnauthorizedAccessException
                or System.ComponentModel.Win32Exception)
            {
                throw new CirctScalarCandidateException("HWC0706",
                    "Pinned CIRCT ToolBridge invocation refused: " + ex.Message);
            }
        }

        // The tool's own version banner AND its fixed release executable hash
        // are mandatory. The CLI alone cannot verify the distribution archive.
        ToolInvocationResult version = await InvokeAsync(clocked
            ? ToolAuditReplay.ClockedFirtoolInvocation(true, workspace, mlir.ContentDigest)
            : new ToolInvocation(circtToolId, ["--version"], workspace,
                TimeSpan.FromMinutes(2), 16_384, environment)).ConfigureAwait(false);
        if (!version.Succeeded || version.ToolId != circtToolId ||
            clocked && (version.Audit is null || version.Audit.ExecutableSha256 != expectedExecutableSha256 ||
                version.Audit.StdoutSha256 != Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(version.StandardOutput)))) ||
            !version.StandardOutput.Split('\n').Any(line =>
                line.TrimEnd('\r') == "CIRCT " + QualifiedRelease) ||
            !string.Equals(version.ExecutableSha256, expectedExecutableSha256,
                StringComparison.OrdinalIgnoreCase))
            throw new CirctScalarCandidateException("HWC0708",
                $"Unqualified CIRCT version/hash (expected {QualifiedRelease} " +
                $"{expectedExecutableSha256}; observed hash {version.ExecutableSha256}; " +
                $"exit {version.ExitCode}; truncated {version.OutputTruncated}).");

        string fileName = "cw_" + mlir.ContentDigest + ".mlir";
        string path = Path.Combine(workspace, fileName);
        // CreateNew refuses pre-existing paths, including symlinks. A failed
        // write/cancel/export MUST NOT leave a poisoned deterministic filename.
        // Never delete a path we did not successfully create.
        bool created = false;
        try
        {
            try
            {
                await using (FileStream stream = new FileStream(path, FileMode.CreateNew,
                    FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
                {
                    created = true;
                    await using StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false));
                    await writer.WriteAsync(mlir.Text.AsMemory(), cancellationToken);
                }
            }
            catch (IOException ex)
            {
                throw new CirctScalarCandidateException("HWC0705",
                    "Cannot create/write exclusive candidate MLIR file: " + ex.Message);
            }

            IReadOnlyList<string> exportArguments = circtToolId == "firtool"
                ? ["--format=mlir", "--verilog", fileName, "-o", "-"]
                : ["--export-verilog", fileName, "-o", "/dev/null"];
            ToolInvocationResult result = await InvokeAsync(clocked
                ? ToolAuditReplay.ClockedFirtoolInvocation(false, workspace, mlir.ContentDigest)
                : new ToolInvocation(circtToolId, exportArguments, workspace,
                    TimeSpan.FromMinutes(2), 1_048_576, environment)).ConfigureAwait(false);
            if (!string.Equals(result.ExecutableSha256, expectedExecutableSha256,
                    StringComparison.OrdinalIgnoreCase) ||
                result.ToolId != circtToolId)
                throw new CirctScalarCandidateException("HWC0708",
                    "CIRCT executable hash/tool identity changed between version and export.");

            // The bridge's result is untrusted until successful/complete. Reject
            // extra modules and partial output even with exit code zero.
            string sv = result.StandardOutput;
            bool validModule = HasExpectedModule(sv, module.Name, clocked, out int headerCount, out int endingCount);
            if (!result.Succeeded || !validModule)
                throw new CirctScalarCandidateException("HWC0707",
                    $"CIRCT did not emit exactly one complete {module.Name} candidate (exit {result.ExitCode}, " +
                    $"truncated {result.OutputTruncated}, modules {headerCount}, ends {endingCount}). " +
                    result.StandardError[..Math.Min(result.StandardError.Length, 4096)]);

            string digest = Convert.ToHexString(SHA256.HashData(
                Encoding.UTF8.GetBytes(sv))).ToLowerInvariant();
            if (clocked && (result.Audit is null || result.Audit.StdoutSha256 != digest ||
                result.Audit.ExecutableSha256 != expectedExecutableSha256))
                throw new CirctScalarCandidateException("HWC0708", "Incomplete clocked export audit.");
            return new CirctScalarCandidateArtifacts(mlir.Text, mlir.ContentDigest,
                sv, digest, result.ExecutableSha256, result.StandardError)
            {
                CanonicalHwirSha256 = canonicalHwirSha256,
                ScalarAdmissionSha256 = clocked ? "" : design.CanonicalDigest,
                DeclaredSourceIdentitySha256 = clocked ? module.Origin?.IdentityDigest ?? "" : module.Origin!.IdentityDigest,
                ModuleName = module.Name,
                CirctVersionExitCode = version.ExitCode,
                CirctExportExitCode = result.ExitCode,
                FirtoolVersionStdout = clocked ? version.StandardOutput : "",
                VersionToolAudit = version.Audit,
                ExportToolAudit = result.Audit
            };
        }
        finally
        {
            if (created)
                File.Delete(path);
        }
    }
}
