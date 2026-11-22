using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Bindings.Resolution;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>
/// Immutable compiler input byte snapshot for the bounded candidate-only semantic frontend.
/// This is NOT an independent P02/CW-INT-04 source verifier or a HardwareBridge sidecar reader.
/// The caller must independently qualify all compiler/assembly provenance before acceptance.
/// </summary>
public sealed class PinnedRoslynCandidateInputs
{
    private readonly byte[] _source;
    private readonly byte[] _coreLibrary;
    private readonly string[] _defines;
    private readonly RoslynIndependentBindingCapture? _profiledCapture;
    private readonly string? _profileDigest;

    public PinnedRoslynCandidateInputs(RoslynIndependentBindingCapture capture, string primarySourcePath)
    {
        ArgumentNullException.ThrowIfNull(capture);
        if (capture.CscProfile is null)
            throw new ArgumentException("An explicit Csc v2 profile is required.", nameof(capture));
        RoslynBindingCapturedFile primary = capture.Sources.Single(f => f.RelativePath == primarySourcePath);
        _profiledCapture = capture;
        _profileDigest = RoslynIndependentBindingSourceVerifier.ComputeCompilerInputsDigest(capture,
            Hash(capture.Pe), Hash(capture.Pdb));
        _source = primary.Bytes.ToArray();
        _coreLibrary = [];
        _defines = [];
        SourcePath = primary.RelativePath;
        AssemblyName = capture.AssemblyName;
        SourceByteSha256 = Hash(_source);
        CoreLibrarySha256 = "";
    }

    public PinnedRoslynCandidateInputs(string sourcePath, string assemblyName,
        byte[] sourceBytes, byte[] coreLibraryImage, IEnumerable<string>? defines = null)
    {
        ArgumentNullException.ThrowIfNull(sourceBytes);
        ArgumentNullException.ThrowIfNull(coreLibraryImage);
        if (string.IsNullOrWhiteSpace(sourcePath) || sourcePath.StartsWith('/') ||
            sourcePath.Contains('\\') || sourcePath.Split('/').Any(s => s is "" or "." or "..") ||
            string.IsNullOrWhiteSpace(assemblyName) || assemblyName.Length > 256)
            throw new ArgumentException("An unambiguous relative source path and assembly are required.");
        _source = (byte[])sourceBytes.Clone();
        _coreLibrary = (byte[])coreLibraryImage.Clone();
        _defines = (defines ?? []).ToArray();
        if (_source.Length is < 1 or > 8_000_000 ||
            _coreLibrary.Length is < 1 or > 32_000_000 ||
            (_source.Length >= 3 && _source[0] == 0xef && _source[1] == 0xbb && _source[2] == 0xbf) ||
            _defines.Length > 32 || _defines.Any(d => !Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(d)) ||
            !_defines.SequenceEqual(_defines.OrderBy(x => x, StringComparer.Ordinal), StringComparer.Ordinal) ||
            _defines.Distinct(StringComparer.Ordinal).Count() != _defines.Length)
            throw new ArgumentException("Source/reference/defines budget or canonical encoding violated.");
        // Strict UTF-8: never silently replace malformed bytes before semantic binding.
        _ = new UTF8Encoding(false, true).GetString(_source);
        SourcePath = sourcePath;
        AssemblyName = assemblyName;
        SourceByteSha256 = Hash(_source);
        CoreLibrarySha256 = Hash(_coreLibrary);
    }

    public string SourcePath { get; }
    public string AssemblyName { get; }
    public string SourceByteSha256 { get; }
    public string CoreLibrarySha256 { get; }

    public string ComputeInputsDigest(HwToolchainIdentity toolchain)
    {
        ArgumentNullException.ThrowIfNull(toolchain);
        if (_profileDigest is not null)
            return Hash(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
            {
                Schema = "CircuitWeave/roslyn-bounded-candidate-inputs/v2",
                SourcePath, AssemblyName, CompilerInputsDigest = _profileDigest, Toolchain = toolchain
            })));
        return Hash(Encoding.UTF8.GetBytes(string.Join("\n", new[]
        {
            "CircuitWeave/roslyn-bounded-candidate-inputs/v1",
            SourcePath, AssemblyName, SourceByteSha256, CoreLibrarySha256,
            "Csc:Release;deterministic;safe;unchecked;DLL;CSharp15-preview",
            string.Join(",", _defines), toolchain.SdkVersion, toolchain.LanguageVersion,
            toolchain.RoslynVersion ?? "", toolchain.HardwareLanguageProfile, toolchain.BackendId, ""
        })));
    }

    public HardwareSourceRequest CreateRequest(HwToolchainIdentity toolchain,
        string exactRootSelector) => new(
            _profiledCapture?.Sources.Select(f => f.RelativePath).ToArray() ?? [SourcePath],
            [exactRootSelector],
            _profiledCapture?.Metadata.Select(f => "sha256:" +
                Convert.ToHexString(SHA256.HashData(f.Bytes.Span)).ToLowerInvariant()).ToArray() ??
                ["sha256:" + CoreLibrarySha256],
            [exactRootSelector], toolchain, ComputeInputsDigest(toolchain));

    internal Dictionary<string, string> SourcePins() =>
        _profiledCapture?.Sources.ToDictionary(f => f.RelativePath,
            f => Convert.ToHexString(SHA256.HashData(f.Bytes.Span)).ToLowerInvariant(),
            StringComparer.Ordinal) ?? new(StringComparer.Ordinal) { [SourcePath] = SourceByteSha256 };

    internal bool MatchesSdk(string sdk) =>
        _profiledCapture?.CscProfile?.SdkPin is not string pinned || pinned == sdk;

    internal bool MetadataMatchesLegacyRuntime() => _profiledCapture is not null ||
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(File.ReadAllBytes(typeof(object).Assembly.Location)),
            Convert.FromHexString(CoreLibrarySha256));

    /// <summary>Only a test/authoring convenience. This derived hash is NOT source qualification.</summary>
    public HardwareBindingSource DescribeSource(string repository, string commit,
        string type, string member, IReadOnlyList<string> parameters, string returnType)
    {
        CSharpCompilation compilation = Compile();
        var identity = new HardwareBindingSource
        {
            Repository = repository, Commit = commit, Path = SourcePath, Assembly = AssemblyName,
            Type = type, Member = member, MemberKind = "method",
            ParameterTypes = parameters, ReturnType = returnType,
            GenericArity = 0
        };
        IMethodSymbol[] methods = compilation.GetTypeByMetadataName(type)?
            .GetMembers(member).OfType<IMethodSymbol>().Where(m =>
                m.DeclaringSyntaxReferences is [var declaration] && declaration.SyntaxTree.FilePath == SourcePath &&
                m.Parameters.Select(p => RoslynHardwareSymbolFingerprint.CanonicalType(p.Type))
                    .SequenceEqual(parameters, StringComparer.Ordinal) &&
                RoslynHardwareSymbolFingerprint.CanonicalType(m.ReturnType) == returnType).Take(2).ToArray() ?? [];
        if (methods.Length != 1 || compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
            throw new ArgumentException("Requested method is not a uniquely compilable source-owned symbol.");
        IMethodSymbol method = methods[0];
        string textHash = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
            method.DeclaringSyntaxReferences.Single().SyntaxTree);
        return identity with
        {
            SourceDigest = textHash,
            SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(method, identity, textHash)
        };
    }

    internal CSharpCompilation Compile(CancellationToken cancellationToken = default)
    {
        if (_profiledCapture is not null)
            return RoslynIndependentBindingSourceVerifier.Compile(_profiledCapture, cancellationToken);
        string text = new UTF8Encoding(false, true).GetString(_source);
        CSharpParseOptions parse = new(LanguageVersion.Preview,
            DocumentationMode.Parse, SourceCodeKind.Regular, preprocessorSymbols: _defines);
        SyntaxTree tree = CSharpSyntaxTree.ParseText(text, parse, SourcePath, Encoding.UTF8);
        return CSharpCompilation.Create(AssemblyName, [tree],
            [MetadataReference.CreateFromImage(_coreLibrary)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: OptimizationLevel.Release, checkOverflow: false,
                allowUnsafe: false, deterministic: true));
    }

    internal byte[] CoreImage() => (byte[])_coreLibrary.Clone();
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}

public sealed class BoundedRoslynCandidateException(string code, string message)
    : Exception(code + ": " + message)
{
    public string Code { get; } = code;
}

/// <summary>
/// Exact-symbol, straight-line scalar IOperation -> canonical HWIR candidate.
/// Does not read source paths, invoke BridgeHwir compilers, or grant verification authority.
/// hwp-scalar-v1 remains the deliberately narrow admitted HWIR profile.
/// </summary>
public sealed class BoundedRoslynHardwareFrontend(PinnedRoslynCandidateInputs inputs) : IHardwareFrontend
{
    public HardwareFrontendResult Extract(HardwareSourceRequest request,
        HardwareBindingEntry binding, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(binding);
        cancellationToken.ThrowIfCancellationRequested();
        HardwareFrontendResult Refuse(string code, string message) =>
            new(new HardwareAdmissionReport(HwAdmissionVerdict.Refused,
                [new HwDiagnostic(code, HwDiagnosticSeverity.Error, message)],
                null, binding.Policy?.LanguageProfile ?? ""), null, []);

        if (binding.Source is null || binding.Hardware is null ||
            binding.Policy is null || binding.Implementation is null || binding.Evidence is null ||
            request.Toolchain is null || request.SourcePaths is null ||
            request.OwnedBodyReferences is null || request.MetadataOnlyReferences is null ||
            request.RootSelectors is null)
            return Refuse("HWR0600", "Missing request or binding fields.");
        HardwareBindingSource source = binding.Source;
        string selector = source.Type + "." + source.Member + "(" +
            string.Join(",", source.ParameterTypes ?? []) + "):" + source.ReturnType;
        HwToolchainIdentity toolchain = request.Toolchain;
        HardwareSourceRequest expected = inputs.CreateRequest(toolchain, selector);
        if (toolchain.HardwareLanguageProfile != "hwp-scalar-v1" ||
            binding.Policy.LanguageProfile != "hwp-scalar-v1" ||
            toolchain.LanguageVersion != "15.0" ||
            string.IsNullOrWhiteSpace(toolchain.SdkVersion) ||
            !inputs.MatchesSdk(toolchain.SdkVersion) ||
            toolchain.RoslynVersion != typeof(CSharpCompilation).Assembly.GetName().Version?.ToString() ||
            !request.SourcePaths.SequenceEqual(expected.SourcePaths) ||
            !request.OwnedBodyReferences.SequenceEqual(expected.OwnedBodyReferences) ||
            !request.RootSelectors.SequenceEqual(expected.RootSelectors) ||
            !request.MetadataOnlyReferences.SequenceEqual(expected.MetadataOnlyReferences) ||
            request.SourceInputsDigest != expected.SourceInputsDigest ||
            source.Assembly != inputs.AssemblyName || source.Path != inputs.SourcePath ||
            binding.Hardware.Kind != "combinational" ||
            binding.Hardware.Clock is not null || binding.Hardware.Reset is not null ||
            binding.Hardware.Overflow is not null and not "wrap" ||
            binding.Hardware.LatencyCycles is not null and not 0 ||
            binding.Hardware.InitiationInterval is not null and not 1)
            return Refuse("HWR0601", "Pinned Csc/source/request/profile/contract identity disagrees.");

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!inputs.MetadataMatchesLegacyRuntime())
                throw new BoundedRoslynCandidateException("HWR0602", "Metadata image is not the loaded core library.");
            CSharpCompilation compilation = inputs.Compile(cancellationToken);
            if (compilation.GetDiagnostics(cancellationToken)
                .Any(d => d.Severity == DiagnosticSeverity.Error))
                throw new BoundedRoslynCandidateException("HWR0603", "Pinned Csc compilation has diagnostics.");
            ExactRoslynMethodResolution exact =
                new RoslynHardwareSymbolResolver().ResolveWithEvidence(compilation, source);
            IMethodSymbol method = exact.Method;
            SyntaxTree tree = method.DeclaringSyntaxReferences.Single().SyntaxTree;
            Dictionary<string, string> pins = inputs.SourcePins();
            RoslynOwnedBodyClosure closure = new RoslynOwnedBodyClosureAnalyzer()
                .Analyze(compilation, method, pins, maxMethods: 16, cancellationToken: cancellationToken);
            MethodDeclarationSyntax declaration = (MethodDeclarationSyntax)method.DeclaringSyntaxReferences
                .Single().GetSyntax(cancellationToken);
            SemanticModel model = compilation.GetSemanticModel(tree);
            IOperation? body = declaration.Body is not null
                ? model.GetOperation(declaration.Body, cancellationToken)
                : (model.GetOperation(declaration, cancellationToken) as IMethodBodyOperation)?.ExpressionBody;
            if (body is null)
                throw new BoundedRoslynCandidateException("HWR0604", "No owned IOperation method body.");
            HardwareAdmissionReport report = new RoslynHardwareBodyInspector()
                .AnalyzeBody(method, body, null, binding, cancellationToken);
            if (report.Verdict != HwAdmissionVerdict.Admitted)
                return new(report, null, []);

            HwBitVectorType resultType = ScalarType(method.ReturnType);
            HwPortContract[] ports = method.Parameters.Select(p =>
                new HwPortContract(p.Name, HwPortDirection.Input, ScalarType(p.Type)))
                .Append(new HwPortContract("result", HwPortDirection.Output, resultType)).ToArray();
            if (ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != ports.Length ||
                ports.Length > 17 ||
                binding.Hardware.ResultWidth is { } w && w != resultType.Width ||
                binding.Hardware.Signedness is { } s &&
                    s != (resultType.Signedness == HwSignedness.Signed ? "signed" : "unsigned") ||
                string.IsNullOrWhiteSpace(binding.Hardware.SemanticId) ||
                string.IsNullOrWhiteSpace(binding.Hardware.ModuleName))
                throw new BoundedRoslynCandidateException("HWR0605", "Module/port contract is not exactly scalar.");
            HwSourceOrigin origin = SourceOrigin(source, method, exact.SymbolDigest,
                declaration.GetLocation().GetLineSpan().StartLinePosition);
            BoundedScalarOperationLowerer lowerer = new(compilation, source, cancellationToken);
            (IReadOnlyList<HwNode> nodes, string value) = lowerer.Lower(method);
            HwHardwareContract contract = new(binding.Hardware.SemanticId,
                HwModuleKind.Combinational, ports, new HwTimingContract(0, 1));
            HwModule module = new(binding.Hardware.ModuleName, binding.Hardware.ModuleName,
                ports, [.. nodes, new HwOutputDriveNode("out_driver", "result", value, origin)],
                [], contract, origin);
            HwDesign design = new("hwir/v0.1", module.Id, [module], toolchain, []);
            HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(design, cancellationToken);
            if (!validation.Accepted || validation.Validated is null)
                throw new BoundedRoslynCandidateException("HWR0606", "HWIR semantic validation refused: " +
                    string.Join("; ", validation.Diagnostics.Select(d => d.Code + ": " + d.Message)));
            HwSourceSymbolIdentity identity = new(source.Repository, source.Commit, source.Path,
                inputs.AssemblyName, source.Type, source.Member, source.MemberKind,
                source.ParameterTypes, source.ReturnType, source.GenericArity,
                exact.SourceDigest, exact.SymbolDigest);
            HardwareAdmissionReport admitted = new(HwAdmissionVerdict.Admitted, [],
                identity, binding.Policy.LanguageProfile, validation.Validated.CanonicalDigest);
            // Source-node line and column live on node.Origin; these mappings are advisory.
            HwSourceOrigin[] maps = module.Nodes.Where(n => n.Origin is not null)
                .Select(n => n.Origin!).Prepend(origin).Distinct().ToArray();
            _ = closure.CanonicalDigest; // A necessary call graph preflight, not independent evidence.
            return new(admitted, design, maps);
        }
        catch (BoundedRoslynCandidateException ex) { return Refuse(ex.Code, ex.Message); }
        catch (RoslynHardwareResolutionException ex) { return Refuse(ex.Code, ex.Message); }
        catch (RoslynOwnedClosureException ex) { return Refuse(ex.Code, ex.Message); }
        catch (IndependentBindingSourceRefusal ex) { return Refuse(ex.Code, ex.Message); }
        catch (BadImageFormatException ex) { return Refuse("HWR0602", ex.Message); }
        catch (IOException ex) { return Refuse("HWR0602", ex.Message); }
        catch (UnauthorizedAccessException ex) { return Refuse("HWR0602", ex.Message); }
        catch (ArgumentException ex) { return Refuse("HWR0603", ex.Message); }
    }

    internal static HwSourceOrigin SourceOrigin(HardwareBindingSource source, IMethodSymbol method,
        string symbolDigest, Microsoft.CodeAnalysis.Text.LinePosition location,
        HwSourceRole role = HwSourceRole.Primary) =>
        new(source.Repository, source.Commit, source.Path, source.Assembly!,
            source.Type, method.Name, symbolDigest, role,
            location.Line + 1, location.Character + 1);

    internal static HwBitVectorType ScalarType(ITypeSymbol? type) => type?.SpecialType switch
    {
        SpecialType.System_SByte => new(8, HwSignedness.Signed),
        SpecialType.System_Byte => new(8),
        SpecialType.System_Int16 => new(16, HwSignedness.Signed),
        SpecialType.System_UInt16 => new(16),
        SpecialType.System_Int32 => new(32, HwSignedness.Signed),
        SpecialType.System_UInt32 => new(32),
        SpecialType.System_Int64 => new(64, HwSignedness.Signed),
        SpecialType.System_UInt64 => new(64),
        SpecialType.System_Boolean => new(1),
        _ => throw new BoundedRoslynCandidateException("HWR0607", "Unsupported C# type.")
    };
}

internal sealed class BoundedScalarOperationLowerer(
    CSharpCompilation compilation, HardwareBindingSource source,
    CancellationToken cancellationToken)
{
    private readonly List<HwNode> _nodes = [];
    private readonly HashSet<IMethodSymbol> _active = new(SymbolEqualityComparer.Default);
    private int _serial;

    public (IReadOnlyList<HwNode>, string) Lower(IMethodSymbol root)
    {
        Dictionary<ISymbol, string> parameters = new(SymbolEqualityComparer.Default);
        foreach (IParameterSymbol p in root.Parameters) parameters.Add(p, p.Name);
        string result = Method(root, parameters);
        return (_nodes.ToArray(), result);
    }

    private string Method(IMethodSymbol method, Dictionary<ISymbol, string> values)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_active.Add(method) || _active.Count > 16)
            throw new BoundedRoslynCandidateException("HWR0608", "Recursive/oversized source call graph.");
        try
        {
            MethodDeclarationSyntax declaration = method.DeclaringSyntaxReferences
                .Select(x => x.GetSyntax(cancellationToken)).OfType<MethodDeclarationSyntax>().Single();
            SemanticModel model = compilation.GetSemanticModel(declaration.SyntaxTree);
            IOperation? body = declaration.Body is not null
                ? model.GetOperation(declaration.Body, cancellationToken)
                : (model.GetOperation(declaration, cancellationToken) as IMethodBodyOperation)?.ExpressionBody;
            if (body is not IBlockOperation block)
                throw new BoundedRoslynCandidateException("HWR0609", "Not a straight-line semantic block.");
            string? returned = null;
            foreach (IOperation statement in block.Operations)
            {
                cancellationToken.ThrowIfCancellationRequested();
                switch (statement)
                {
                    case IVariableDeclarationGroupOperation declarations when returned is null:
                        foreach (IVariableDeclaratorOperation variable in
                            declarations.Declarations.SelectMany(x => x.Declarators))
                        {
                            if (variable.Initializer is null || values.ContainsKey(variable.Symbol))
                                throw new BoundedRoslynCandidateException("HWR0609", "Uninitialized/reassigned local.");
                            values.Add(variable.Symbol, Value(variable.Initializer.Value, values, method));
                        }
                        break;
                    case IReturnOperation ret when returned is null && ret.ReturnedValue is not null:
                        returned = Value(ret.ReturnedValue, values, method);
                        break;
                    default:
                        throw new BoundedRoslynCandidateException("HWR0609",
                            "No branches, assignments, EH or post-return statements: " + statement.Kind);
                }
            }
            return returned ?? throw new BoundedRoslynCandidateException("HWR0609", "Missing scalar return.");
        }
        finally { _active.Remove(method); }
    }

    private string Value(IOperation op, Dictionary<ISymbol, string> values, IMethodSymbol owner)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_nodes.Count >= 64)
            throw new BoundedRoslynCandidateException("HWR0610", "HWIR 64-node budget exceeded.");
        switch (op)
        {
            case IConditionalOperation conditional when conditional.WhenFalse is not null &&
                conditional.Condition is IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals } equality &&
                equality.OperatorMethod is null && !equality.IsChecked &&
                equality.Type?.SpecialType == SpecialType.System_Boolean &&
                SymbolEqualityComparer.Default.Equals(equality.LeftOperand.Type, equality.RightOperand.Type) &&
                SymbolEqualityComparer.Default.Equals(conditional.WhenTrue.Type, conditional.Type) &&
                SymbolEqualityComparer.Default.Equals(conditional.WhenFalse.Type, conditional.Type):
            {
                string left = Value(equality.LeftOperand, values, owner);
                string right = Value(equality.RightOperand, values, owner);
                string condition = Emit("eq", [left, right], new HwBitVectorType(1), owner, equality);
                string whenTrue = Value(conditional.WhenTrue, values, owner);
                string whenFalse = Value(conditional.WhenFalse, values, owner);
                return Emit("mux", [condition, whenTrue, whenFalse],
                    BoundedRoslynHardwareFrontend.ScalarType(conditional.Type), owner, op);
            }
            case IParameterReferenceOperation p when values.TryGetValue(p.Parameter, out string? parameterValue):
                return parameterValue;
            case ILocalReferenceOperation l when values.TryGetValue(l.Local, out string? localValue):
                return localValue;
            case IParenthesizedOperation parenthesis:
                return Value(parenthesis.Operand, values, owner);
            case ILiteralOperation literal when literal.ConstantValue.HasValue:
                return Constant(literal.ConstantValue.Value, BoundedRoslynHardwareFrontend.ScalarType(literal.Type), owner, op);
            case IConversionOperation conversion when !conversion.IsChecked &&
                !conversion.Conversion.IsUserDefined && conversion.OperatorMethod is null:
            {
                string value = Value(conversion.Operand, values, owner);
                HwBitVectorType from = BoundedRoslynHardwareFrontend.ScalarType(conversion.Operand.Type);
                HwBitVectorType to = BoundedRoslynHardwareFrontend.ScalarType(conversion.Type);
                if (from == to) return value;
                if (from.Width != to.Width)
                {
                    HwBitVectorType intermediate = new(to.Width, from.Signedness);
                    value = Emit(from.Width < to.Width ?
                        (from.Signedness == HwSignedness.Signed ? "sext" : "zext") : "trunc",
                        [value], intermediate, owner, op);
                    from = intermediate;
                }
                return from == to ? value : Emit("bitcast", [value], to, owner, op);
            }
            case IUnaryOperation unary when !unary.IsChecked &&
                unary.OperatorMethod is null &&
                unary.OperatorKind is (UnaryOperatorKind.BitwiseNegation or UnaryOperatorKind.Minus):
            {
                HwBitVectorType resultType = BoundedRoslynHardwareFrontend.ScalarType(unary.Type);
                if (resultType.Width is not (32 or 64) ||
                    BoundedRoslynHardwareFrontend.ScalarType(unary.Operand.Type) != resultType)
                    throw new BoundedRoslynCandidateException("HWR0614",
                        "Unary type/promotion does not have qualified integer HWIR semantics.");
                string operand = Value(unary.Operand, values, owner);
                if (unary.OperatorKind == UnaryOperatorKind.BitwiseNegation)
                    return Emit("not", [operand], resultType, owner, op);
                string zero = Constant(0, resultType, owner, op);
                return Emit("sub", [zero, operand], resultType, owner, op);
            }
            case IBinaryOperation shift when !shift.IsChecked &&
                shift.OperatorMethod is null &&
                shift.OperatorKind is (BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift):
            {
                HwBitVectorType resultType = BoundedRoslynHardwareFrontend.ScalarType(shift.Type);
                if (resultType.Width is not (32 or 64) ||
                    BoundedRoslynHardwareFrontend.ScalarType(shift.LeftOperand.Type) != resultType ||
                    shift.RightOperand.Type?.SpecialType != SpecialType.System_Int32)
                    throw new BoundedRoslynCandidateException("HWR0615",
                        "Only built-in Int32 shift counts and 32/64-bit exact-width operands are allowed.");

                // HWIR's qualified shift operations take unsigned bit patterns.
                // C# shift counts are Int32 and use low five/six bits (including
                // negative counts). Sign-extend count for 64 bits BEFORE bitcast,
                // then bitcast signed data for the operation without losing bits.
                HwBitVectorType bitsType = new(resultType.Width, HwSignedness.Unsigned);
                string left = Value(shift.LeftOperand, values, owner);
                if (resultType.Signedness == HwSignedness.Signed)
                    left = Emit("bitcast", [left], bitsType, owner, shift.LeftOperand);
                string right = Value(shift.RightOperand, values, owner);
                if (resultType.Width == 64)
                    right = Emit("sext", [right], new HwBitVectorType(64, HwSignedness.Signed),
                        owner, shift.RightOperand);
                right = Emit("bitcast", [right], bitsType, owner, shift.RightOperand);
                string opcode = shift.OperatorKind == BinaryOperatorKind.LeftShift
                    ? (resultType.Width == 32 ? "shl32_mask5" : "shl64_mask6")
                    : resultType.Signedness == HwSignedness.Signed
                        ? (resultType.Width == 32 ? "ashr32_mask5" : "ashr64_mask6")
                        : (resultType.Width == 32 ? "lshr32_mask5" : "lshr64_mask6");
                string result = Emit(opcode, [left, right], bitsType, owner, op);
                return resultType == bitsType ? result :
                    Emit("bitcast", [result], resultType, owner, op);
            }
            case IBinaryOperation binary when !binary.IsChecked &&
                binary.OperatorMethod is null &&
                binary.OperatorKind == BinaryOperatorKind.Equals &&
                binary.Type?.SpecialType == SpecialType.System_Boolean &&
                SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.RightOperand.Type):
            {
                string left = Value(binary.LeftOperand, values, owner);
                string right = Value(binary.RightOperand, values, owner);
                return Emit("eq", [left, right], new HwBitVectorType(1), owner, op);
            }
            case IBinaryOperation binary when !binary.IsChecked &&
                binary.OperatorMethod is null &&
                binary.OperatorKind is (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                    BinaryOperatorKind.Multiply or BinaryOperatorKind.And or
                    BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr):
            {
                HwBitVectorType type = BoundedRoslynHardwareFrontend.ScalarType(binary.Type);
                if (BoundedRoslynHardwareFrontend.ScalarType(binary.LeftOperand.Type) != type ||
                    BoundedRoslynHardwareFrontend.ScalarType(binary.RightOperand.Type) != type)
                    throw new BoundedRoslynCandidateException("HWR0611", "Binary type/promotion mismatch.");
                string left = Value(binary.LeftOperand, values, owner);
                string right = Value(binary.RightOperand, values, owner);
                string opcode = binary.OperatorKind switch
                {
                    BinaryOperatorKind.Add => "add",
                    BinaryOperatorKind.Subtract => "sub",
                    BinaryOperatorKind.Multiply => "mul",
                    BinaryOperatorKind.And => "and",
                    BinaryOperatorKind.Or => "or",
                    _ => "xor"
                };
                return Emit(opcode, [left, right], type, owner, op);
            }
            case IInvocationOperation call when call.Instance is null &&
                call.TargetMethod.IsStatic && !call.TargetMethod.IsVirtual &&
                !call.TargetMethod.IsGenericMethod && !call.TargetMethod.IsExtern &&
                SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingAssembly, compilation.Assembly) &&
                call.Arguments.Length == call.TargetMethod.Parameters.Length:
            {
                Dictionary<ISymbol, string> args = new(SymbolEqualityComparer.Default);
                foreach (IArgumentOperation arg in call.Arguments)
                {
                    if (arg.ArgumentKind != ArgumentKind.Explicit ||
                        arg.Parameter is null || args.ContainsKey(arg.Parameter))
                        throw new BoundedRoslynCandidateException("HWR0612", "Nonexplicit/ambiguous argument.");
                    args.Add(arg.Parameter, Value(arg.Value, values, owner));
                }
                return Method(call.TargetMethod, args);
            }
            default:
                throw new BoundedRoslynCandidateException("HWR0613",
                    "Unsupported scalar IOperation: " + op.Kind);
        }
    }

    private string Constant(object? value, HwBitVectorType type, IMethodSymbol owner, IOperation op)
    {
        BigInteger bits = value switch
        {
            byte v => v, sbyte v => v, short v => v, ushort v => v,
            int v => v, uint v => v, long v => v, ulong v => v,
            bool v => v ? BigInteger.One : BigInteger.Zero,
            _ => throw new BoundedRoslynCandidateException("HWR0613", "Noninteger constant.")
        };
        BigInteger mask = (BigInteger.One << type.Width) - 1;
        bits &= mask;
        char[] chars = new char[type.Width];
        for (int i = type.Width - 1; i >= 0; i--)
        {
            chars[i] = (bits & BigInteger.One) == BigInteger.One ? '1' : '0';
            bits >>= 1;
        }
        string id = NextId();
        _nodes.Add(new HwConstantNode(id, type, new string(chars), Origin(owner, op)));
        return id;
    }

    private string Emit(string opcode, IReadOnlyList<string> operands, HwBitVectorType type,
        IMethodSymbol owner, IOperation operation)
    {
        string id = NextId();
        _nodes.Add(new HwOperationNode(id, opcode, operands.ToArray(), type,
            HwOverflowMode.Wrap, HwFaultSemantics.None, Origin(owner, operation)));
        return id;
    }

    private string NextId() => "n" + (_serial++).ToString("D4", System.Globalization.CultureInfo.InvariantCulture);

    private HwSourceOrigin Origin(IMethodSymbol owner, IOperation operation)
    {
        HardwareBindingSource identity = source with
        {
            Path = operation.Syntax.SyntaxTree.FilePath,
            Type = owner.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                .Replace("global::", "", StringComparison.Ordinal),
            Member = owner.Name,
            ParameterTypes = owner.Parameters.Select(p =>
                RoslynHardwareSymbolFingerprint.CanonicalType(p.Type)).ToArray(),
            ReturnType = RoslynHardwareSymbolFingerprint.CanonicalType(owner.ReturnType)
        };
        string digest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(
            owner, identity, RoslynHardwareSymbolFingerprint.ComputeSourceDigest(owner.Locations[0].SourceTree!));
        HwSourceRole role = identity.Path == source.Path && identity.Type == source.Type &&
            identity.Member == source.Member && digest == source.SymbolDigest
            ? HwSourceRole.Primary : HwSourceRole.DependencyBody;
        return BoundedRoslynHardwareFrontend.SourceOrigin(identity, owner, digest,
            operation.Syntax.GetLocation().GetLineSpan().StartLinePosition, role);
    }
}
