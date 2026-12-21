using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Fail-closed path and argv plan for a captured primary Csc command that will later be
/// submitted to the Windows AppContainer host. Planning does not launch a compiler and
/// does not establish production execution, provenance, independent replay, or admission.
/// </summary>
public static class CscAppContainerReplayPlanV1
{
    public const string Schema = "circuitweave.csc-appcontainer-replay-plan/v1";
    public const string PinnedGoldenCommit = "6946ccab9d888f7dae0a4d8e18480f436138acd9";
    public const string PinnedGoldenTree = "243a67c8ef462c1da2d1f06df9bee2c31508cb40";
    public const int MaximumInputs = 4096;
    public const int MaximumRebases = 4096;
    private static readonly JsonSerializerOptions ArgvJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly JsonSerializerOptions ClosureProfileJson = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    /// <summary>
    /// Externally declared mapping for one absolute file operand. The hash and Core role
    /// must match the independently resolved V2 input row before a target path is emitted.
    /// </summary>
    public sealed record InputRebase(
        int TokenOrdinal,
        int CoreRowOrdinal,
        string TokenKind,
        string CoreRole,
        string OriginalTokenPath,
        string SandboxRelativePath,
        long Bytes,
        string Sha256);

    /// <summary>Externally pinned identity binding for this one Golden capture and its output set.</summary>
    public sealed record GoldenCaptureBinding(
        string GoldenCommit,
        string GoldenTree,
        string CaptureIndexSha256,
        string CaptureRootSha256,
        string CoreIndexSha256,
        string CoreClosureSha256,
        string CscClosureProfileSha256,
        string GeneratedOutputProfileSha256,
        string CompilerOutputProfileSha256,
        string ExpectedOutputManifestSha256);

    public sealed record Request(
        CscCandidateInputResolverV1.Result Candidate,
        ReadOnlyMemory<byte> CapturedCscClosureProfileBytes,
        CscCapturedCompilerOutputProfileV4.Profile CapturedOutputProfile,
        string ExpectedCapturedOutputProfileSha256,
        CscCapturedGeneratedOutputProfileV3.Profile CapturedGeneratedOutputProfile,
        string ExpectedCapturedGeneratedOutputProfileSha256,
        GoldenCaptureBinding GoldenBinding,
        string ExpectedGoldenCaptureBindingSha256,
        string ExactWorkingDirectoryAlias,
        string WorkspaceRootRelativePath,
        string SandboxRootAbsolutePath,
        ImmutableArray<InputRebase> AbsoluteInputRebases,
        string ExpectedAbsoluteInputRebaseManifestSha256);

    public sealed record PlannedWorkspaceFile(
        int TokenOrdinal,
        int CoreRowOrdinal,
        string TokenKind,
        string CoreRole,
        string SandboxRelativePath,
        long Bytes,
        string Sha256);

    public sealed record PlannedArgument(int Ordinal, string OriginalToken, string LaunchToken,
        string Kind, bool RewrittenAbsoluteInput);

    public sealed record OutputRequirement(string Role, string CapturedTokenPath,
        string LaunchRelativePath, string PhysicalSandboxRelativePath, string Access,
        string JunctionLinkRelativePath, string JunctionTargetRelativePath);

    public sealed record PlannedGeneratedOutput(int DriverOrdinal, int CoreRowOrdinal,
        string LogicalPath, string CapturedAbsolutePath, string LaunchRelativePath,
        string PhysicalSandboxRelativePath, long Bytes, string Sha256);

    public sealed record OutputJunctionRequirement(string LinkRelativePath, string TargetRelativePath);

    public sealed record Result(
        string Schema,
        string Status,
        string Execution,
        string Provenance,
        string Admission,
        string IndependentReplay,
        GoldenCaptureBinding GoldenBinding,
        string GoldenCaptureBindingSha256,
        string ExpectedOutputManifestSha256,
        string CommandNodeId,
        string PrimaryArgvSha256,
        string AbsoluteInputRebaseManifestSha256,
        string ExactWorkingDirectoryAlias,
        string WorkspaceRootRelativePath,
        ImmutableArray<PlannedWorkspaceFile> WorkspaceFiles,
        ImmutableArray<PlannedArgument> Arguments,
        ImmutableArray<OutputRequirement> Outputs,
        ImmutableArray<OutputJunctionRequirement> OutputJunctions,
        ImmutableArray<CscCapturedCompilerOutputProfileV4.OutputRow> ExpectedOutputs,
        ImmutableArray<PlannedGeneratedOutput> ExpectedGeneratedOutputs,
        bool Runnable,
        ImmutableArray<string> Blockers,
        ImmutableArray<string> Diagnostics);

    /// <summary>Creates an immutable plan after rejoining every command/input/output pin.</summary>
    public static Result Plan(Request request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!OperatingSystem.IsWindows())
            throw new InvalidDataException("Captured primary Csc path planning is Windows-only.");
        Validation validation = ValidateCandidateAndProfile(request);
        CscClosureProfileV1.Command command = validation.Command;

        string workspaceRelative = SafeRelative(request.WorkspaceRootRelativePath);
        string sandboxRoot = Path.GetFullPath(request.SandboxRootAbsolutePath);
        if (!Path.IsPathFullyQualified(request.SandboxRootAbsolutePath))
            throw new InvalidDataException("Sandbox root must be an absolute host path.");

        CscCandidateInputResolverV1.Result candidate = request.Candidate;
        CscCapturedCompilerOutputProfileV4.Profile outputProfile = request.CapturedOutputProfile;
        CscCapturedGeneratedOutputProfileV3.Profile generatedProfile = request.CapturedGeneratedOutputProfile;
        string cwd = CanonicalWindowsAbsolute(command.WorkingDirectory);
        if (!StringComparer.Ordinal.Equals(request.ExactWorkingDirectoryAlias, command.WorkingDirectory) ||
            !StringComparer.OrdinalIgnoreCase.Equals(CanonicalWindowsAbsolute(request.ExactWorkingDirectoryAlias), cwd))
            throw new InvalidDataException("Working-directory alias must preserve the captured absolute CWD spelling exactly.");
        string tempRoot = Path.GetFullPath(Path.GetTempPath());
        if (!IsUnderWindows(cwd, tempRoot))
            throw new InvalidDataException("Captured CWD alias must be a strict descendant of the Windows TEMP root.");

        CscCandidateInputResolverV1.CommandToken[] tokens = candidate.CommandTokens
            .OrderBy(value => value.Ordinal).ToArray();
        if (tokens.Length == 0 || tokens.Length > 20_000 ||
            tokens.Where((token, index) => token.Ordinal != index).Any())
            throw new InvalidDataException("Captured command token order is empty, oversized, or non-contiguous.");
        if (command.Argv is not { Length: > 0 } || command.Argv.Length != tokens.Length ||
            command.Argv.OrderBy(value => value.Ordinal).Where((token, index) =>
                token.Ordinal != index || token.Ordinal != tokens[index].Ordinal || token.Token != tokens[index].Token ||
                token.Kind != tokens[index].Kind || token.CoreRowOrdinal != tokens[index].CoreRowOrdinal).Any())
            throw new InvalidDataException("Resolver tokens differ from the exact captured primary argv order.");
        string argvSha = ComputeArgvSha256(tokens.Select(token => token.Token));
        if (!FixedHex(argvSha, command.ArgvSha256) || !FixedHex(argvSha, outputProfile.PrimaryArgvSha256))
            throw new InvalidDataException("Captured argv tokens differ from primary profile SHA-256 pins.");

        Dictionary<int, CscCandidateInputResolverV1.ResolvedInput> inputByOrdinal = candidate.Inputs.ToDictionary(input => input.TokenOrdinal);
        Dictionary<int, InputRebase> rebaseByOrdinal = ValidateRebases(request.AbsoluteInputRebases, inputByOrdinal);
        string rebaseManifestSha = ComputeAbsoluteInputRebaseManifestSha256(request.AbsoluteInputRebases);
        if (!FixedHex(rebaseManifestSha, request.ExpectedAbsoluteInputRebaseManifestSha256))
            throw new InvalidDataException("Absolute input rebase manifest differs from its external SHA-256 pin.");
        ImmutableArray<PlannedWorkspaceFile>.Builder plannedFiles = ImmutableArray.CreateBuilder<PlannedWorkspaceFile>();
        ImmutableArray<PlannedArgument>.Builder plannedArguments = ImmutableArray.CreateBuilder<PlannedArgument>(tokens.Length);
        HashSet<string> stagedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<int> seenInputOrdinals = new HashSet<int>();

        foreach (CscCandidateInputResolverV1.CommandToken token in tokens)
        {
            if (token.Kind == "option")
            {
                plannedArguments.Add(new(token.Ordinal, token.Token, token.Token, token.Kind, false));
                continue;
            }

            if (!inputByOrdinal.TryGetValue(token.Ordinal, out CscCandidateInputResolverV1.ResolvedInput? input) ||
                input.Token != token.Token || input.TokenKind != token.Kind ||
                input.CoreRowOrdinal != token.CoreRowOrdinal || !seenInputOrdinals.Add(token.Ordinal))
                throw new InvalidDataException("A file operand does not join to exactly one frozen input row.");

            (string optionPrefix, string operandPath, bool quoted) = ParseInputOperand(token);
            string stagedRelative;
            string launchToken;
            bool absolute = IsWindowsAbsolute(operandPath);
            if (absolute)
            {
                if (!rebaseByOrdinal.TryGetValue(token.Ordinal, out InputRebase? rebase))
                    throw new InvalidDataException("Absolute file input has no SHA-bound rebase row at argv ordinal " + token.Ordinal + ".");
                if (!StringComparer.Ordinal.Equals(operandPath, input.OriginalVirtualPath) ||
                    !StringComparer.Ordinal.Equals(rebase.OriginalTokenPath, operandPath) ||
                    rebase.TokenKind != input.TokenKind || rebase.CoreRole != input.CoreRole ||
                    rebase.CoreRowOrdinal != input.CoreRowOrdinal || rebase.Bytes != input.ByteCount ||
                    !FixedHex(rebase.Sha256, input.Sha256))
                    throw new InvalidDataException("Absolute input rebase row is stale or role/hash-mismatched at argv ordinal " + token.Ordinal + ".");
                stagedRelative = SafeRelative(rebase.SandboxRelativePath);
                string absoluteTarget = Path.GetFullPath(Path.Combine(sandboxRoot, stagedRelative));
                if (!IsUnder(absoluteTarget, sandboxRoot))
                    throw new InvalidDataException("Rebased absolute input escaped the sandbox root.");
                string launchPath = absoluteTarget;
                launchToken = PrefixAndQuote(optionPrefix, launchPath, quoted, token.Kind == "source");
                _ = rebaseByOrdinal.Remove(token.Ordinal);
            }
            else
            {
                if (rebaseByOrdinal.ContainsKey(token.Ordinal))
                    throw new InvalidDataException("Relative file operand must not carry an absolute-input rebase row.");
                if (!PathEquals(Path.GetFullPath(operandPath, cwd), input.OriginalVirtualPath))
                    throw new InvalidDataException("Relative operand does not resolve to its captured original virtual path.");
                string relativeOperand = SafeRelative(operandPath);
                stagedRelative = SafeRelative(Path.Combine(workspaceRelative, relativeOperand));
                launchToken = token.Token;
            }

            if (!stagedPaths.Add(stagedRelative))
                throw new InvalidDataException("Two captured file inputs map to the same sandbox path.");
            plannedFiles.Add(new(input.TokenOrdinal, input.CoreRowOrdinal, input.TokenKind,
                input.CoreRole, stagedRelative, input.ByteCount, input.Sha256.ToLowerInvariant()));
            plannedArguments.Add(new(token.Ordinal, token.Token, launchToken, token.Kind, absolute));
        }

        if (seenInputOrdinals.Count != inputByOrdinal.Count || rebaseByOrdinal.Count != 0)
            throw new InvalidDataException("Candidate contains unconsumed file rows or unbound rebase rows.");

        (ImmutableArray<OutputRequirement> outputs,
            ImmutableArray<OutputJunctionRequirement> outputJunctions,
            ImmutableArray<PlannedGeneratedOutput> generatedOutputs) = PlanOutputs(tokens, command,
                outputProfile, generatedProfile, candidate, workspaceRelative, cwd);
        ImmutableArray<string>.Builder blockers = ImmutableArray.CreateBuilder<string>();
        if (PathEntryExists(request.ExactWorkingDirectoryAlias))
            blockers.Add("ExternalWorkingDirectoryAliasPathAlreadyExists:" + request.ExactWorkingDirectoryAlias);
        OutputJunctionRequirement outputRoot = outputJunctions.Single();
        foreach (PlannedWorkspaceFile input in plannedFiles)
            if (IsSameOrUnder(input.SandboxRelativePath, outputRoot.LinkRelativePath))
                blockers.Add("CapturedInputOverlapsWritableCompilerOutputJunction:" + input.TokenOrdinal + ":" + input.SandboxRelativePath);
        // The tested host still uses path-based ACL operations; do not report a runnable
        // Golden launch plan until same-user path-replacement resistance is independently qualified.
        blockers.Add("WindowsHostConcurrentPathReplacementThreatModelNotQualified");
        string status = blockers.Any(value => value.StartsWith("CapturedInputOverlapsWritableCompilerOutputJunction:", StringComparison.Ordinal) ||
            value.StartsWith("ExternalWorkingDirectoryAliasPathAlreadyExists:", StringComparison.Ordinal))
            ? "Blocked" : "CandidateOnly";
        return new(Schema, status, "NotEstablished", "NotEstablished", "NotAdmitted",
            "NotRun", request.GoldenBinding, validation.GoldenBindingSha256,
            validation.OutputManifestSha256, command.NodeId, argvSha, rebaseManifestSha, request.ExactWorkingDirectoryAlias,
            workspaceRelative, plannedFiles.ToImmutable(), plannedArguments.ToImmutable(), outputs,
            outputJunctions, outputProfile.OutputRows.ToImmutableArray(), generatedOutputs,
            false, blockers.ToImmutable(), []);
    }

    public static string ComputeArgvSha256(IEnumerable<string> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(tokens, ArgvJson);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>Computes a canonical hash for the caller-pinned V4 output-profile object.</summary>
    public static string ComputeCapturedOutputProfileSha256(
        CscCapturedCompilerOutputProfileV4.Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(profile)));
    }

    /// <summary>Computes a canonical hash for the caller-pinned V3 generated-output profile object.</summary>
    public static string ComputeCapturedGeneratedOutputProfileSha256(
        CscCapturedGeneratedOutputProfileV3.Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(profile)));
    }

    /// <summary>Hashes the canonical two-profile compiler and generated output set.</summary>
    public static string ComputeExpectedOutputManifestSha256(
        CscCapturedCompilerOutputProfileV4.Profile compilerProfile,
        CscCapturedGeneratedOutputProfileV3.Profile generatedProfile)
    {
        ArgumentNullException.ThrowIfNull(compilerProfile);
        ArgumentNullException.ThrowIfNull(generatedProfile);
        var manifest = new
        {
            Schema = "circuitweave.csc-appcontainer-expected-output-manifest/v1",
            CompilerOutputs = compilerProfile.OutputRows.OrderBy(row => row.Role, StringComparer.Ordinal)
                .ThenBy(row => row.RelativePath, StringComparer.Ordinal),
            GeneratedOutputs = generatedProfile.GeneratedOutputs.OrderBy(row => row.DriverOrdinal)
                .Select(row => new { row.DriverOrdinal, row.CoreRowOrdinal, row.LogicalPath, row.Bytes, Sha256 = row.Sha256.ToLowerInvariant() })
        };
        return Hash(JsonSerializer.SerializeToUtf8Bytes(manifest));
    }

    /// <summary>Hashes the caller-provided pinned capture identity binding.</summary>
    public static string ComputeGoldenCaptureBindingSha256(GoldenCaptureBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        return Hash(JsonSerializer.SerializeToUtf8Bytes(binding));
    }

    /// <summary>Computes a canonical, ordinal-sorted pin for all absolute-input rebase rows.</summary>
    public static string ComputeAbsoluteInputRebaseManifestSha256(ImmutableArray<InputRebase> rows)
    {
        if (rows.IsDefault || rows.Length > MaximumRebases)
            throw new InvalidDataException("Absolute input rebase rows are absent or exceed the bound.");
        var canonical = rows.OrderBy(row => row.TokenOrdinal).Select(row => new
        {
            row.TokenOrdinal,
            row.CoreRowOrdinal,
            row.TokenKind,
            row.CoreRole,
            row.OriginalTokenPath,
            row.SandboxRelativePath,
            row.Bytes,
            Sha256 = row.Sha256.ToLowerInvariant()
        });
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(canonical)));
    }

    private sealed record Validation(CscClosureProfileV1.Command Command,
        string GoldenBindingSha256, string OutputManifestSha256);

    private static Validation ValidateCandidateAndProfile(Request request)
    {
        CscCandidateInputResolverV1.Result candidate = request.Candidate ??
            throw new InvalidDataException("Candidate input result is required.");
        CscCapturedCompilerOutputProfileV4.Profile profile = request.CapturedOutputProfile ??
            throw new InvalidDataException("Captured V4 output profile is required.");
        CscCapturedGeneratedOutputProfileV3.Profile generatedProfile = request.CapturedGeneratedOutputProfile ??
            throw new InvalidDataException("Captured V3 generated-output profile is required.");
        GoldenCaptureBinding goldenBinding = request.GoldenBinding ??
            throw new InvalidDataException("Pinned Golden capture binding is required.");
        if (candidate.Schema != CscCandidateInputResolverV1.Schema || candidate.Status != "CandidateOnly" ||
            candidate.ProjectRole != "primary" || candidate.Execution != "NotEstablished" ||
            candidate.Provenance != "NotEstablished" || candidate.Admission != "NotAdmitted" ||
            candidate.Inputs.IsDefault || candidate.Inputs.Length is 0 or > MaximumInputs ||
            candidate.CommandTokens.IsDefault || candidate.GeneratedWitnesses.IsDefault)
            throw new InvalidDataException("Resolver candidate is stale, incomplete, or carries authority claims.");
        if (request.CapturedCscClosureProfileBytes.IsEmpty ||
            request.CapturedCscClosureProfileBytes.Length > CscClosureProfileV1.MaxProfileBytes ||
            !FixedHex(Hash(request.CapturedCscClosureProfileBytes.Span), candidate.CscClosureProfileSha256))
            throw new InvalidDataException("Captured Csc closure profile bytes are absent, oversized, or stale.");
        CscClosureProfileV1.Profile closure = JsonSerializer.Deserialize<CscClosureProfileV1.Profile>(
            request.CapturedCscClosureProfileBytes.Span, ClosureProfileJson) ??
            throw new InvalidDataException("Captured Csc closure profile is missing.");
        if (closure.Schema != CscClosureProfileV1.Schema || closure.Disposition != "candidate-only" ||
            closure.Claims is not { Execution: "NotEstablished", Provenance: "NotEstablished", Admission: "NotAdmitted" } ||
            !FixedHex(closure.CoreIndexSha256, candidate.CoreIndexSha256) ||
            !FixedHex(closure.CoreClosureSha256, candidate.CoreClosureSha256) ||
            closure.Commands is null)
            throw new InvalidDataException("Captured Csc closure profile pins or authority claims differ.");
        CscClosureProfileV1.Command[] selectedCommands = closure.Commands
            .Where(value => value?.ProjectRole == "primary" && value.NodeId == candidate.CommandNodeId).ToArray();
        if (selectedCommands.Length != 1)
            throw new InvalidDataException("Captured closure profile must contain exactly one selected primary command.");
        CscClosureProfileV1.Command command = selectedCommands[0];
        if (command.ProjectRole != "primary" || command.NodeId != candidate.CommandNodeId ||
            profile.Schema != CscCapturedCompilerOutputProfileV4.Schema ||
            profile.Disposition != "candidate-only" || profile.Execution != "NotEstablished" ||
            profile.Provenance != "NotEstablished" || profile.Admission != "NotAdmitted" ||
            profile.IndependentReplay != "NotRun" || profile.PrimaryNodeId != candidate.CommandNodeId ||
            !FixedHex(profile.CscClosureProfileSha256, candidate.CscClosureProfileSha256) ||
            !FixedHex(profile.CoreIndexSha256, candidate.CoreIndexSha256) ||
            !FixedHex(profile.CoreClosureSha256, candidate.CoreClosureSha256) ||
            profile.RequiredOutputRoles is not ["compiler-pe", "compiler-pdb", "compiler-refout"] ||
            profile.OutputRows is null || profile.OutputRows.Length < 3 || profile.OutputRows.Length > 4096)
            throw new InvalidDataException("Captured primary command and V4 output profile pins/claims differ.");
        if (!FixedHex(ComputeCapturedOutputProfileSha256(profile), request.ExpectedCapturedOutputProfileSha256))
            throw new InvalidDataException("Captured V4 output profile differs from its external SHA-256 pin.");
        if (generatedProfile.Schema != CscCapturedGeneratedOutputProfileV3.Schema ||
            generatedProfile.Disposition != "candidate-only" || generatedProfile.Execution != "NotEstablished" ||
            generatedProfile.Provenance != "NotEstablished" || generatedProfile.Admission != "NotAdmitted" ||
            generatedProfile.IndependentReplay != "NotRun" ||
            generatedProfile.PrimaryNodeId != candidate.CommandNodeId ||
            !FixedHex(generatedProfile.PrimaryArgvSha256, profile.PrimaryArgvSha256) ||
            !FixedHex(generatedProfile.CscClosureProfileSha256, candidate.CscClosureProfileSha256) ||
            !FixedHex(generatedProfile.CoreIndexSha256, candidate.CoreIndexSha256) ||
            !FixedHex(generatedProfile.CoreClosureSha256, candidate.CoreClosureSha256) ||
            generatedProfile.SourceOperands is null || generatedProfile.GeneratedOutputs is null ||
            generatedProfile.Outputs is null ||
            !FixedHex(ComputeCapturedGeneratedOutputProfileSha256(generatedProfile),
                request.ExpectedCapturedGeneratedOutputProfileSha256))
            throw new InvalidDataException("Captured V3 generated-source profile, claims, or pins differ.");
        string outputManifestSha = ComputeExpectedOutputManifestSha256(profile, generatedProfile);
        if (!goldenBinding.GoldenCommit.Equals(PinnedGoldenCommit, StringComparison.OrdinalIgnoreCase) ||
            !goldenBinding.GoldenTree.Equals(PinnedGoldenTree, StringComparison.OrdinalIgnoreCase) ||
            !FixedHex(goldenBinding.CaptureIndexSha256, closure.HbIndexSha256) ||
            !FixedHex(goldenBinding.CaptureRootSha256, closure.HbClosureRootSha256) ||
            !FixedHex(goldenBinding.CoreIndexSha256, candidate.CoreIndexSha256) ||
            !FixedHex(goldenBinding.CoreClosureSha256, candidate.CoreClosureSha256) ||
            !FixedHex(goldenBinding.CscClosureProfileSha256, candidate.CscClosureProfileSha256) ||
            !FixedHex(goldenBinding.GeneratedOutputProfileSha256,
                ComputeCapturedGeneratedOutputProfileSha256(generatedProfile)) ||
            !FixedHex(goldenBinding.CompilerOutputProfileSha256,
                ComputeCapturedOutputProfileSha256(profile)) ||
            !FixedHex(goldenBinding.ExpectedOutputManifestSha256, outputManifestSha))
            throw new InvalidDataException("Golden commit/tree, capture/Core/profile, or expected-output manifest binding differs.");
        string bindingSha = ComputeGoldenCaptureBindingSha256(goldenBinding);
        if (!FixedHex(bindingSha, request.ExpectedGoldenCaptureBindingSha256))
            throw new InvalidDataException("Golden capture binding differs from its external SHA-256 pin.");
        if (request.AbsoluteInputRebases.IsDefault || request.AbsoluteInputRebases.Length > MaximumRebases)
            throw new InvalidDataException("Explicit absolute input rebase rows are required, even when empty.");
        return new(command, bindingSha, outputManifestSha);
    }

    private static Dictionary<int, InputRebase> ValidateRebases(ImmutableArray<InputRebase> rows,
        Dictionary<int, CscCandidateInputResolverV1.ResolvedInput> inputByOrdinal)
    {
        Dictionary<int, InputRebase> result = new Dictionary<int, InputRebase>();
        foreach (InputRebase row in rows)
        {
            if (row is null || row.TokenOrdinal < 0 || row.CoreRowOrdinal < 0 || row.Bytes < 0 ||
                !IsSha(row.Sha256) || string.IsNullOrWhiteSpace(row.TokenKind) ||
                string.IsNullOrWhiteSpace(row.CoreRole) || !IsWindowsAbsolute(row.OriginalTokenPath))
                throw new InvalidDataException("Absolute input rebase row is malformed.");
            if (!inputByOrdinal.TryGetValue(row.TokenOrdinal, out CscCandidateInputResolverV1.ResolvedInput? input) ||
                !IsAbsoluteInput(input) || input.CoreRowOrdinal != row.CoreRowOrdinal ||
                input.TokenKind != row.TokenKind || input.CoreRole != row.CoreRole ||
                input.ByteCount != row.Bytes || !FixedHex(input.Sha256, row.Sha256) ||
                !PathEquals(input.OriginalVirtualPath, row.OriginalTokenPath))
                throw new InvalidDataException("Rebase row is unbound or stale at argv ordinal " + row.TokenOrdinal + ".");
            _ = SafeRelative(row.SandboxRelativePath);
            if (!result.TryAdd(row.TokenOrdinal, row))
                throw new InvalidDataException("Duplicate absolute input rebase row.");
        }
        return result;
    }

    private static bool IsAbsoluteInput(CscCandidateInputResolverV1.ResolvedInput input)
    {
        (_, string path, _) = ParseInputOperand(new(input.TokenOrdinal, input.Token,
            input.TokenKind, input.CoreRowOrdinal));
        return IsWindowsAbsolute(path);
    }

    private static (string Prefix, string Path, bool Quoted) ParseInputOperand(
        CscCandidateInputResolverV1.CommandToken token)
    {
        if (token.Kind == "source") return ("", token.Token, false);
        int colon = token.Token.IndexOf(':');
        if (colon <= 1 || token.Token[0] is not ('/' or '-'))
            throw new InvalidDataException("File-valued argv operand has no supported option prefix at ordinal " + token.Ordinal + ".");
        string prefix = token.Token[..(colon + 1)];
        string optionName = token.Token[1..colon].ToLowerInvariant();
        bool allowed = token.Kind switch
        {
            "reference" => optionName is "reference" or "r" or "link",
            "analyzer" => optionName == "analyzer",
            "analyzer-config" => optionName == "analyzerconfig",
            "additional" => optionName is "additionalfile" or "additionalfilelist",
            "embedded" => optionName is "embed" or "embeddedresource",
            "source-link" => optionName is "sourcelink" or "sourcelinkfile",
            "app-config" => optionName is "appconfig" or "appconfigfile",
            _ => false
        };
        if (!allowed)
            throw new InvalidDataException("Unsupported file-valued argv option/kind pairing at ordinal " + token.Ordinal + ".");
        string value = token.Token[(colon + 1)..];
        bool quoted = value.Length >= 2 && value[0] == '"' && value[^1] == '"';
        if (quoted) value = value[1..^1];
        if (value.Contains('"')) throw new InvalidDataException("File operand contains a malformed quote.");
        return (prefix, value, quoted);
    }

    private static (ImmutableArray<OutputRequirement> Outputs,
        ImmutableArray<OutputJunctionRequirement> Junctions,
        ImmutableArray<PlannedGeneratedOutput> GeneratedOutputs) PlanOutputs(
        CscCandidateInputResolverV1.CommandToken[] tokens,
        CscClosureProfileV1.Command command,
        CscCapturedCompilerOutputProfileV4.Profile profile,
        CscCapturedGeneratedOutputProfileV3.Profile generatedProfile,
        CscCandidateInputResolverV1.Result candidate, string workspaceRoot, string capturedCwd)
    {
        OutputOption[] options = tokens.Where(token => token.Kind == "option")
            .Select(token => ParseOutputOption(token)).Where(value => value is not null)
            .Select(value => value!).ToArray();
        string Option(string name, bool required = true)
        {
            string[] values = options.Where(value => value.Name == name).Select(value => value.Value).ToArray();
            if (values.Length == 0 && !required) return "";
            if (values.Length != 1 || string.IsNullOrWhiteSpace(values[0]))
                throw new InvalidDataException("Captured command must contain exactly one " + name + " output option.");
            return values[0];
        }

        string pe = SafeRelative(Option("out"));
        string pdbValue = Option("pdb", required: false);
        string pdb = pdbValue.Length == 0 ? Path.ChangeExtension(pe, ".pdb") : SafeRelative(pdbValue);
        string refout = SafeRelative(Option("refout"));
        string generated = SafeRelative(Option("generatedfilesout"));
        if (!PathEquals(Path.ChangeExtension(pe, ".pdb"), pdb))
            throw new InvalidDataException("Captured PE/PDB paths must be adjacent with the same base name.");

        Dictionary<string, int> roleCounts = profile.OutputRows.GroupBy(row => row.Role, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        foreach (string role in new[] { "compiler-pe", "compiler-pdb", "compiler-refout" })
            if (!roleCounts.TryGetValue(role, out int count) || count != 1)
                throw new InvalidDataException("Captured output profile must pin exactly one " + role + " row.");
        if (profile.OutputRows.Length != 3 ||
            profile.OutputRows.Any(row => row.Role is not ("compiler-pe" or "compiler-pdb" or "compiler-refout") ||
                row.Bytes < 0 || !IsSha(row.Sha256) || string.IsNullOrWhiteSpace(row.RelativePath)))
            throw new InvalidDataException("V4 profile must pin exactly the three compiler outputs; generator outputs are separately versioned in V3.");
        if (generatedProfile.Outputs.Length != 3 || generatedProfile.ResourceOutputStatus != profile.ResourceOutputStatus)
            throw new InvalidDataException("V3 compiler outputs/resource state differ from the V4 profile contract.");
        foreach (CscCapturedCompilerOutputProfileV4.OutputRow v4Output in profile.OutputRows)
        {
            CscCapturedGeneratedOutputProfileV3.OutputRow[] v3Rows = generatedProfile.Outputs
                .Where(row => row.Role == v4Output.Role).ToArray();
            if (v3Rows.Length != 1 || v3Rows[0].Bytes != v4Output.Bytes ||
                !FixedHex(v3Rows[0].Sha256, v4Output.Sha256))
                throw new InvalidDataException("V3/V4 compiler output rows differ by role, byte count, or SHA-256.");
        }

        CscCandidateInputResolverV1.ResolvedInput[] sourceInputs = candidate.Inputs
            .Where(input => input.TokenKind == "source").OrderBy(input => input.TokenOrdinal).ToArray();
        if (generatedProfile.SourceOperands.Length != sourceInputs.Length ||
            generatedProfile.GeneratedOutputs.Length != candidate.GeneratedWitnesses.Length ||
            generatedProfile.GeneratedOutputs.Length == 0)
            throw new InvalidDataException("V3 source/generated output counts do not cover frozen primary inputs/witnesses.");
        for (int i = 0; i < sourceInputs.Length; i++)
        {
            CscCapturedGeneratedOutputProfileV3.SourceOperand source = generatedProfile.SourceOperands[i];
            CscCandidateInputResolverV1.ResolvedInput input = sourceInputs[i];
            if (source.Ordinal != i || source.CoreRowOrdinal != input.CoreRowOrdinal ||
                source.NodeId != command.NodeId || source.LogicalPath != input.LogicalPath ||
                source.Bytes != input.ByteCount || !FixedHex(source.Sha256, input.Sha256))
                throw new InvalidDataException("V3 source operand order or bytes differ from exact captured argv inputs.");
        }
        // The generator output directory must be an absolute child of CWD, never CWD itself.
        if (command.GeneratorOutputDirectory is null ||
            !IsUnderWindows(command.GeneratorOutputDirectory, capturedCwd) ||
            PathEquals(command.GeneratorOutputDirectory, capturedCwd))
            throw new InvalidDataException("Captured generator output directory must be a strict descendant of captured CWD.");
        ImmutableArray<PlannedGeneratedOutput>.Builder generatedOutputs = ImmutableArray.CreateBuilder<PlannedGeneratedOutput>(generatedProfile.GeneratedOutputs.Length);
        string capturedGeneratedDirectory = Path.GetFullPath(command.GeneratorOutputDirectory);
        string generatedRelativeRoot = SafeRelative(Path.GetRelativePath(capturedCwd, capturedGeneratedDirectory));
        for (int i = 0; i < generatedProfile.GeneratedOutputs.Length; i++)
        {
            CscCapturedGeneratedOutputProfileV3.GeneratedOutput row = generatedProfile.GeneratedOutputs[i];
            CscCandidateInputResolverV1.GeneratedWitness witness = candidate.GeneratedWitnesses
                .SingleOrDefault(value => value.CoreRowOrdinal == row.CoreRowOrdinal) ??
                throw new InvalidDataException("V3 generated output row is absent from frozen Core witnesses.");
            if (row.DriverOrdinal != i || row.NodeId != command.NodeId || row.LogicalPath != witness.LogicalPath ||
                row.Bytes != witness.ByteCount || !FixedHex(row.Sha256, witness.Sha256))
                throw new InvalidDataException("V3 generated output order or digest differs from the frozen Core witness.");
            string sourcePath = Path.GetFullPath(witness.OriginalVirtualPath);
            if (!IsUnderWindows(sourcePath, capturedGeneratedDirectory))
                throw new InvalidDataException("Generated source output witness is outside captured /generatedfilesout.");
            string relativeToGenerated = Path.GetRelativePath(capturedGeneratedDirectory, sourcePath);
            string launchPath = SafeRelative(Path.Combine(generatedRelativeRoot, relativeToGenerated));
            string physicalPath = SafeRelative(Path.Combine("outputs", "compiler-obj", "generated", relativeToGenerated));
            generatedOutputs.Add(new(i, row.CoreRowOrdinal, row.LogicalPath, sourcePath,
                launchPath, physicalPath, row.Bytes, row.Sha256.ToLowerInvariant()));
        }

        string refoutDirectory = SafeRelative(Path.GetDirectoryName(refout) ?? "");
        string generatedDirectory = SafeRelative(generated);
        string objDirectory = SafeRelative(Path.GetDirectoryName(pe) ?? "");
        if (pe.Equals(pdb, StringComparison.OrdinalIgnoreCase) ||
            !IsSameOrUnder(refoutDirectory, objDirectory) || !IsSameOrUnder(generatedDirectory, objDirectory) ||
            IsSameOrUnder(objDirectory, refoutDirectory) || IsSameOrUnder(objDirectory, generatedDirectory))
            throw new InvalidDataException("Captured output paths overlap incompatible PE/PDB, refout, or generated destinations.");

        string objLink = SafeRelative(Path.Combine(workspaceRoot, objDirectory));
        const string objTarget = "outputs/compiler-obj";
        string pePhysical = SafeRelative(Path.Combine(objTarget, Path.GetRelativePath(objDirectory, pe)));
        string pdbPhysical = SafeRelative(Path.Combine(objTarget, Path.GetRelativePath(objDirectory, pdb)));
        string refoutPhysical = SafeRelative(Path.Combine(objTarget, Path.GetRelativePath(objDirectory, refout)));
        if (Path.IsPathRooted(capturedCwd) == false)
            throw new InvalidDataException("Captured working directory is not absolute.");
        ImmutableArray<OutputRequirement> outputRequirements =
        [
            new("compiler-pe", pe, SafeRelative(Path.Combine(workspaceRoot, pe)), pePhysical, "DirectoryJunctionOutputRoot", objLink, objTarget),
            new("compiler-pdb", pdb, SafeRelative(Path.Combine(workspaceRoot, pdb)), pdbPhysical, "DirectoryJunctionOutputRoot", objLink, objTarget),
            new("compiler-refout", refout, SafeRelative(Path.Combine(workspaceRoot, refout)), refoutPhysical, "DirectoryJunctionOutputRoot", objLink, objTarget),
            new("generator-source-root", generated, SafeRelative(Path.Combine(workspaceRoot, generated)),
                SafeRelative(Path.Combine(objTarget, Path.GetRelativePath(objDirectory, generated))), "DirectoryJunctionOutputRoot", objLink, objTarget)
        ];
        ImmutableArray<OutputJunctionRequirement> junctionRequirements = [new(objLink, objTarget)];
        return (outputRequirements, junctionRequirements, generatedOutputs.ToImmutable());
    }

    private sealed record OutputOption(string Name, string Value);
    private static OutputOption? ParseOutputOption(CscCandidateInputResolverV1.CommandToken token)
    {
        foreach (string name in new[] { "out", "pdb", "refout", "generatedfilesout" })
        {
            string prefix = "/" + name + ":";
            string dashPrefix = "-" + name + ":";
            if (token.Token.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return new(name, token.Token[prefix.Length..].Trim('"'));
            if (token.Token.StartsWith(dashPrefix, StringComparison.OrdinalIgnoreCase))
                return new(name, token.Token[dashPrefix.Length..].Trim('"'));
        }
        return null;
    }

    private static string PrefixAndQuote(string prefix, string path, bool quoted, bool source) =>
        (source ? "" : prefix) + (quoted ? "\"" + path + "\"" : path);

    private static string SafeRelative(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 32_768 || IsWindowsAbsolute(value) ||
            Path.IsPathRooted(value) || value.StartsWith('\\') || value.StartsWith('/'))
            throw new InvalidDataException("Captured sandbox-relative path is empty, rooted, or oversized.");
        string normalized = value.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        string full = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "cw-plan-root", normalized));
        string basePath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "cw-plan-root")) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(basePath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Captured relative path escapes its workspace root.");
        return Path.GetRelativePath(basePath.TrimEnd(Path.DirectorySeparatorChar), full);
    }

    private static string CanonicalWindowsAbsolute(string value)
    {
        if (!IsWindowsAbsolute(value)) throw new InvalidDataException("Captured CWD or path is not a fully qualified Windows path.");
        return Path.GetFullPath(value);
    }

    private static bool IsWindowsAbsolute(string value) => value.Length >= 3 &&
        char.IsAsciiLetter(value[0]) && value[1] == ':' && value[2] is '\\' or '/' ||
        value.StartsWith("\\\\", StringComparison.Ordinal);

    private static bool PathEquals(string left, string right)
    {
        try { return StringComparer.OrdinalIgnoreCase.Equals(Path.GetFullPath(left), Path.GetFullPath(right)); }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return false; }
    }

    private static bool IsUnder(string path, string root)
    {
        string canonicalRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string canonicalPath = Path.GetFullPath(path);
        return canonicalPath.StartsWith(canonicalRoot + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsUnderWindows(string path, string root)
    {
        try
        {
            string canonicalRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            string canonicalPath = Path.GetFullPath(path);
            return canonicalPath.StartsWith(canonicalRoot + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        { return false; }
    }

    private static bool PathEntryExists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private static bool IsSameOrUnder(string path, string prefix) =>
        path.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(prefix.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static string Hash(ReadOnlySpan<byte> value) => Convert.ToHexStringLower(SHA256.HashData(value));
    private static bool FixedHex(string actual, string expected) => IsSha(actual) && IsSha(expected) &&
        Convert.FromHexString(actual).AsSpan().SequenceEqual(Convert.FromHexString(expected));
}
