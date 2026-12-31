using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Build a clocked HWIR candidate directly from explicit packed-state source SSA.</summary>
    public HwValidationResult ExtractPackedClockedTransition(PackedStateSelectionV1 selection,
        IReadOnlyDictionary<string, string> outputPorts, string semanticId,
        HwSequentialClockIntent clock, HwToolchainIdentity toolchain, string repository, string commit,
        out IReadOnlyList<ClockedStateWriteV1> writes, CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, HwPackedRegisterControl>? registerControls = null, string? returnPort = null,
        string? expectedReturnType = null, bool internConstants = false, bool sharePureOperations = false,
        bool simplifyPredicates = false, bool narrowArithmetic = false, bool shareArithmetic = false,
        bool balancePredicates = false) =>
        ExtractPackedCore(selection, outputPorts, semanticId, clock, toolchain, repository, commit,
            out writes, cancellationToken, registerControls, returnPort, expectedReturnType,
            internConstants, sharePureOperations, simplifyPredicates, narrowArithmetic, shareArithmetic,
            balancePredicates, false, out _);

    /// <summary>Lower the same typed boundary twice, changing only single-use arithmetic sharing.</summary>
    public HwValidationResult ExtractPackedClockedPair(PackedStateSelectionV1 selection,
        IReadOnlyDictionary<string, string> outputPorts, string semanticId,
        HwSequentialClockIntent clock, HwToolchainIdentity toolchain, string repository, string commit,
        IReadOnlyDictionary<string, HwPackedRegisterControl> registerControls,
        out IReadOnlyList<ClockedStateWriteV1> writes, out HwValidationResult? shared,
        CancellationToken cancellationToken = default) =>
        ExtractPackedCore(selection, outputPorts, semanticId, clock, toolchain, repository, commit,
            out writes, cancellationToken, registerControls, null, null,
            internConstants: true, sharePureOperations: true, simplifyPredicates: true,
            narrowArithmetic: true, shareArithmetic: false, balancePredicates: false,
            requirePair: true, out shared);

    private HwValidationResult ExtractPackedCore(PackedStateSelectionV1 selection,
        IReadOnlyDictionary<string, string> outputPorts, string semanticId,
        HwSequentialClockIntent clock, HwToolchainIdentity toolchain, string repository, string commit,
        out IReadOnlyList<ClockedStateWriteV1> writes, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, HwPackedRegisterControl>? registerControls, string? returnPort,
        string? expectedReturnType, bool internConstants, bool sharePureOperations,
        bool simplifyPredicates, bool narrowArithmetic, bool shareArithmetic,
        bool balancePredicates, bool requirePair, out HwValidationResult? shared)
    {
        writes = [];
        shared = null;
        static HwValidationResult Refuse(string reason, string? path = null, int? start = null, int? length = null) =>
            new(false, null, [new("HWI0304", HwDiagnosticSeverity.Error, reason, path, start, length)]);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (selection is null || outputPorts is null || clock is null || toolchain is null ||
                string.IsNullOrWhiteSpace(repository) || string.IsNullOrWhiteSpace(commit) ||
                string.IsNullOrWhiteSpace(semanticId))
                return Refuse("Packed transition requires explicit source, output, clock, toolchain and repository identities.");
            if (clock is not { Edge: HwClockEdge.Rising, StallPort: null,
                    Reset: { Kind: HwResetKind.Synchronous, Polarity: HwResetPolarity.ActiveHigh,
                        Value: { } resetBits }, EnablePort: { Length: > 0 } enable } ||
                string.IsNullOrWhiteSpace(clock.ModuleId) || string.IsNullOrWhiteSpace(clock.ClockPort) ||
                string.IsNullOrWhiteSpace(clock.Reset.Signal) ||
                (registerControls is null ? !ValidBits(resetBits) : resetBits.Length != 0))
                return Refuse("Packed transition requires a rising clock, active-high synchronous reset, reset bits and enable.");

            PackedStateProjectionResultV1 projection = AnalyzePackedState(selection, cancellationToken);
            if (!projection.Accepted || projection.StateSsa is not { } ssa || projection.Method is not { } method)
                return Refuse(projection.Refusal ?? "The packed state source did not produce typed SSA.");
            // Documentation IDs do not encode an ordinary method's result type.
            if (expectedReturnType is not null && (method.ReturnsVoid
                ? expectedReturnType != "System.Void"
                : method.ReturnType.ContainingNamespace.ToDisplayString() + "." + method.ReturnType.MetadataName != expectedReturnType))
                return Refuse("The selected source return type differs from the requested CLR signature.");
            if (!method.IsStatic || method.ReturnsVoid != (returnPort is null) || method.IsGenericMethod || method.IsAsync ||
                method.IsAbstract || method.IsVirtual || method.IsOverride || method.MethodKind != MethodKind.Ordinary ||
                method.DeclaringSyntaxReferences.Length != 1 ||
                !(method.Parameters[selection.StateOrdinal].RefKind == RefKind.Ref &&
                    method.Parameters[selection.StateOrdinal].Type.TypeKind == TypeKind.Struct ||
                  method.Parameters[selection.StateOrdinal].RefKind == RefKind.None &&
                    method.Parameters[selection.StateOrdinal].Type.TypeKind == TypeKind.Class) ||
                method.GetAttributes().Concat(method.ContainingType.GetAttributes())
                    .Concat(method.ContainingAssembly.GetAttributes()).Any(a =>
                    a.AttributeClass?.Name is "HwIgnoreAttribute" or "HardwareIgnoreAttribute"))
                return Refuse("Only a static ordinary ref-state method without hardware exclusions can define a transition.",
                    selection.SourcePath);

            if (selection.Fields is not { Count: >= 1 and <= 16 } ||
                selection.Fields.Any(f => f is null || string.IsNullOrEmpty(f.FieldName) ||
                    f.FieldName.Split('.').Any(part => part.Length == 0 ||
                        !(char.IsAsciiLetter(part[0]) || part[0] == '_') ||
                        part.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_'))) || f.PhysicalName.Length > 128) ||
                selection.Fields.Select(f => f.PhysicalName).Distinct(StringComparer.Ordinal).Count() != selection.Fields.Count ||
                outputPorts.Count != selection.Fields.Count ||
                !outputPorts.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(selection.Fields.Select(f => f.FieldName)) ||
                outputPorts.Values.Any(string.IsNullOrWhiteSpace) ||
                outputPorts.Values.Distinct(StringComparer.Ordinal).Count() != outputPorts.Count)
                return Refuse("Every declared packed field needs exactly one unique output port.");
            if (string.IsNullOrWhiteSpace(toolchain.SdkVersion) ||
                string.IsNullOrWhiteSpace(toolchain.LanguageVersion) ||
                string.IsNullOrWhiteSpace(toolchain.BackendId) ||
                string.IsNullOrWhiteSpace(toolchain.HardwareLanguageProfile))
                return Refuse("A complete compiler and hardware profile identity is required.");
            if (registerControls is null && selection.Fields.Any(f => f.Width != resetBits.Length))
                return Refuse("Shared reset bits must match every packed register width.", selection.SourcePath);
            if (ssa.InitialValues.Count != selection.Fields.Count || ssa.ExitValues.Count != selection.Fields.Count ||
                projection.FieldBindings.Count != selection.Fields.Count ||
                !ssa.InitialValues.Keys.ToHashSet()
                    .SetEquals(projection.FieldBindings.Select(f => f.Location)) ||
                !ssa.ExitValues.Keys.ToHashSet()
                    .SetEquals(projection.FieldBindings.Select(f => f.Location)))
                return Refuse("Executable state SSA must define one initial and final value per packed field.");

            HashSet<string> reservedPorts = new HashSet<string>(StringComparer.Ordinal)
                { clock.ClockPort, clock.Reset.Signal, enable };
            if (reservedPorts.Count != 3) return Refuse("Clock, reset and enable names must be distinct.");
            foreach (string output in outputPorts.Values)
                if (!reservedPorts.Add(output))
                    return Refuse("Clock, reset, enable and output port names must be distinct.");
            if (returnPort is not null && (string.IsNullOrWhiteSpace(returnPort) || !reservedPorts.Add(returnPort) ||
                selection.ReceiverDomain != PackedStateSelectionV1.NonNullSelectedPaths || registerControls is null))
                return Refuse("A scalar return requires a distinct output port on a typed object transition.");
            IParameterSymbol[] dataParameters = method.Parameters.Where(p => p.Ordinal != selection.StateOrdinal &&
                Behavioral.RoslynBehavioralScalarBuilder.ScalarType(p.Type) is not null).ToArray();
            if (dataParameters.Any(p => p.RefKind != RefKind.None ||
                    Behavioral.RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null))
                return Refuse("Ordinary method parameters must be built-in scalar values.", selection.SourcePath);
            string[] orderedPorts = new string[dataParameters.Length + selection.Fields.Count];
            for (int i = 0; i < dataParameters.Length; i++)
            {
                string name = dataParameters[i].Name;
                if (!reservedPorts.Add(name))
                    return Refuse("A method input collides with a control or output port.");
                orderedPorts[i] = name;
            }
            HashSet<string> enables = new HashSet<string>(StringComparer.Ordinal) { enable };
            if (registerControls is not null)
            {
                if (registerControls.Count != selection.Fields.Count)
                    return Refuse("Every field needs one register control.");
                foreach (PackedStateSliceV1 field in selection.Fields)
                {
                    if (!registerControls.TryGetValue(field.FieldName, out HwPackedRegisterControl? control) || control is null ||
                        !ValidBits(control.ResetBits) || control.ResetBits.Length != field.Width)
                        return Refuse("Register reset bits must match the field's declared width.");
                    if (control.EnablePort is { } name && enables.Add(name) && !reservedPorts.Add(name))
                        return Refuse("Register enable collides with another port.");
                }
            }

            Dictionary<string, string> registerIds = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < selection.Fields.Count; i++)
            {
                string fieldName = selection.Fields[i].FieldName;
                string registerId = "packed_register_" + selection.Fields[i].PhysicalName;
                while (reservedPorts.Contains(registerId)) registerId += "_";
                reservedPorts.Add(registerId);
                registerIds.Add(fieldName, registerId);
                // The value is an internal register output. It is an input only to the
                // combinational materializer and is removed from the external module ports.
                orderedPorts[dataParameters.Length + i] = registerId;
            }

            Dictionary<int, int> ordinalMap = new Dictionary<int, int>();
            for (int i = 0; i < dataParameters.Length; i++)
                ordinalMap.Add(dataParameters[i].Ordinal, i);
            for (int i = 0; i < selection.Fields.Count; i++)
                ordinalMap.Add(method.Parameters.Length + i, dataParameters.Length + i);

            Dictionary<string, string> idMap = new Dictionary<string, string>(StringComparer.Ordinal);
            List<BehavioralInstruction> remapped = new List<Behavioral.BehavioralInstruction>(ssa.ExecutableInstructions.Length);
            for (int i = 0; i < ssa.ExecutableInstructions.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                BehavioralInstruction instruction = ssa.ExecutableInstructions[i];
                string id = "packed_value_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                while (!reservedPorts.Add(id)) id += "_";
                if (!idMap.TryAdd(instruction.Result, id))
                    return Refuse("Executable SSA contains duplicate value identifiers.");
                if (instruction.Operands.Any(operand => !idMap.ContainsKey(operand)))
                    return Refuse("Executable SSA is not in topological order.");
                int? argOrdinal = instruction.ArgumentOrdinal;
                if (instruction.Opcode == Behavioral.BehavioralOpcode.Argument)
                {
                    if (argOrdinal is not int ordinal || !ordinalMap.TryGetValue(ordinal, out int mapped))
                        return Refuse("SSA argument does not match an ordinary or packed state input.");
                    argOrdinal = mapped;
                }
                else if (argOrdinal is not null)
                    return Refuse("Only argument instructions may contain a parameter ordinal.");
                remapped.Add(instruction with
                {
                    Result = id,
                    Operands = Array.AsReadOnly(instruction.Operands.Select(operand => idMap[operand]).ToArray()),
                    ArgumentOrdinal = argOrdinal
                });
            }

            List<BehavioralScalarType> valueTypes = new List<Behavioral.BehavioralScalarType>();
            foreach (IParameterSymbol? parameter in dataParameters)
                valueTypes.Add(Behavioral.RoslynBehavioralScalarBuilder.ScalarType(parameter.Type)!);
            for (int i = 0; i < selection.Fields.Count; i++)
            {
                PackedStateSliceV1 slice = selection.Fields[i];
                IFieldSymbol field = projection.FieldBindings[i].Field;
                BehavioralScalarType? type = Behavioral.RoslynBehavioralScalarBuilder.ScalarType(field.Type);
                if (type is null || type.Width != slice.Width)
                    return Refuse("Packed SSA type does not match the explicit field width.");
                valueTypes.Add(type);
                if (!idMap.ContainsKey(ssa.InitialValues[projection.FieldBindings[i].Location]) || !idMap.ContainsKey(ssa.ExitValues[projection.FieldBindings[i].Location]))
                    return Refuse("Packed state initial or exit value is absent from the executable graph.");
            }

            List<BehavioralFunctionResult> resultTypes = new List<Behavioral.BehavioralFunctionResult>();
            string[] resultIds = new string[selection.Fields.Count + (returnPort is null ? 0 : 1)];
            for (int i = 0; i < selection.Fields.Count; i++)
            {
                IFieldSymbol field = projection.FieldBindings[i].Field;
                BehavioralScalarType? type = Behavioral.RoslynBehavioralScalarBuilder.ScalarType(field.Type);
                if (type is null || type.Width != selection.Fields[i].Width)
                    return Refuse("Packed state result type does not match its explicit field width.");
                resultTypes.Add(new(i, selection.Fields[i].PhysicalName, type));
                resultIds[i] = idMap[ssa.ExitValues[projection.FieldBindings[i].Location]];
            }

            if (returnPort is not null)
            {
                if (ssa.ReturnValue is not { } returned || !idMap.TryGetValue(returned, out string? value) ||
                    Behavioral.RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is not { } returnType ||
                    ssa.ReturnType != returnType || remapped.Single(i => i.Result == value).Type != returnType)
                    return Refuse("The selected method has no matching typed scalar return.");
                resultIds[^1] = value;
                resultTypes.Add(new(resultTypes.Count, returnPort, returnType));
            }
            Dictionary<string, BehavioralHwirOperationMeaning> meanings = new Dictionary<string, Behavioral.BehavioralHwirOperationMeaning>(StringComparer.Ordinal);
            foreach (BehavioralInstruction instruction in remapped)
            {
                if (!Behavioral.BehavioralScalarOperationRules.TryGetProperties(instruction.Opcode, out BehavioralScalarOperationProperties? properties) ||
                    properties is not { Effects: Behavioral.BehavioralScalarEffectKind.None,
                        Faults: Behavioral.BehavioralScalarFaultSemantics.None,
                        HasImplementedHwirMaterialization: true } ||
                    properties.OperandCount != instruction.Operands.Count)
                    return Refuse("Packed graph contains an operation outside the executable HWIR profile.");
                if (instruction.Opcode is not (Behavioral.BehavioralOpcode.Argument or
                    Behavioral.BehavioralOpcode.Constant or Behavioral.BehavioralOpcode.Copy or
                    Behavioral.BehavioralOpcode.UnaryPlus))
                    meanings.Add(instruction.Result,
                        new(HwOverflowMode.Wrap, HwFaultSemantics.None));
            }
            if (remapped.Count is < 1 or > 16_384)
                return Refuse("Packed transition graph exceeds the bounded instruction budget.");

            SyntaxNode declaration = method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken);
            if (declaration is not Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax methodSyntax)
                return Refuse("Packed-state selection must identify an ordinary method.");
            string sourceIdentityDigest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
                selection.SourceSha256.ToLowerInvariant() + "\n" + selection.MethodDocumentationId)));
            LinePosition line = declaration.GetLocation().GetLineSpan().StartLinePosition;
            HwSourceOrigin origin = new(repository, commit, selection.SourcePath, method.ContainingAssembly.Name,
                method.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), method.Name,
                sourceIdentityDigest, HwSourceRole.Primary, line.Line + 1, line.Character + 1,
                declaration.SpanStart, declaration.Span.Length);

            Dictionary<string, string> sourcePins = inputs.SourcePins();
            (IMethodSymbol Symbol, SyntaxReference Site)[] ownedMethods = projection.OwnedHelpers.Prepend(method).Select(symbol =>
                (Symbol: symbol, Site: symbol.DeclaringSyntaxReferences.Single())).ToArray();
            HwSourceOrigin ResolveOrigin(Behavioral.BehavioralOrigin location)
            {
                string path = location.Path.Replace('\\', '/');
                (IMethodSymbol Symbol, SyntaxReference Site) owner = ownedMethods.SingleOrDefault(entry =>
                    entry.Site.SyntaxTree.FilePath.Replace('\\', '/') == path &&
                    entry.Site.Span.Contains(new Microsoft.CodeAnalysis.Text.TextSpan(location.Start, location.Length)));
                if (owner.Symbol is null || !sourcePins.TryGetValue(path, out string? pin))
                    throw new InvalidDataException("Packed SSA source origin does not belong to a pinned method.");
                SyntaxTree tree = owner.Site.SyntaxTree;
                int start = location.Start, length = location.Length;
                if (start < 0 || length < 0 || start > tree.Length - length)
                    throw new InvalidDataException("Packed SSA source span is outside its pinned tree.");
                LinePosition position = tree.GetLineSpan(new(start, length), cancellationToken).StartLinePosition;
                IMethodSymbol symbol = owner.Symbol;
                bool primary = SymbolEqualityComparer.Default.Equals(symbol, method);
                string identity = primary ? sourceIdentityDigest : Convert.ToHexStringLower(SHA256.HashData(
                    Encoding.UTF8.GetBytes(pin.ToLowerInvariant() + "\n" + symbol.GetDocumentationCommentId())));
                return new(repository, commit, path, symbol.ContainingAssembly.Name,
                    symbol.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
                    symbol.Name, identity, primary ? HwSourceRole.Primary : HwSourceRole.DependencyBody,
                    position.Line + 1, position.Character + 1, start, length);
            }

            BehavioralFunctionResultSelector[] selectors = resultIds.Select((value, ordinal) =>
                new Behavioral.BehavioralFunctionResultSelector(ordinal, null, value)).ToArray();
            BehavioralFunctionBoundary boundary = new Behavioral.BehavioralFunctionBoundary(selection.MethodDocumentationId,
                sourceIdentityDigest,
                valueTypes.Select((type, ordinal) =>
                    new Behavioral.BehavioralFunctionParameter(ordinal, type)).ToArray(),
                resultTypes, selectors,
                new Behavioral.BehavioralFunctionBody("packed_entry",
                    [new("packed_entry", remapped, Behavioral.BehavioralTerminatorKind.Return,
                        null, null, null, resultIds)], [], Behavioral.BehavioralFunctionEffectStatus.ProvenPure));

            BehavioralStateTarget[] packedStateTargets = resultTypes.Take(selection.Fields.Count).Select(result => new Behavioral.BehavioralStateTarget(
                result.Name, result.Type, CurrentVersion: 0)).ToArray();
            BehavioralFunctionBoundary transition = Behavioral.BehavioralStateEquation.BindPackedResults(boundary,
                dataParameters.Length, packedStateTargets, cancellationToken, hasScalarReturn: returnPort is not null);
            BehavioralHwirOutputBinding[] outputs = resultTypes.Select((result, ordinal) =>
                new Behavioral.BehavioralHwirOutputBinding(ordinal, result.Name,
                    ordinal == selection.Fields.Count ? returnPort! : outputPorts[selection.Fields[ordinal].FieldName],
                    "packed_driver_" + ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    new(result.Type.Width, result.Type.IsSigned ? HwSignedness.Signed : HwSignedness.Unsigned),
                    AllowAlias: true)).ToArray();
            HwValidationResult Lower(bool sharing, out IReadOnlyList<ClockedStateWriteV1> commits)
            {
                commits = [];
                BehavioralFunctionHwirMaterializationResult materialized = Behavioral.BehavioralFunctionHwirMaterializer.Materialize(boundary,
                    new(clock.ModuleId, clock.ModuleId, semanticId, orderedPorts, outputs, new(0, 1),
                        HwOverflowMode.Wrap, HwFaultSemantics.None, meanings, origin,
                        toolchain with { HardwareLanguageProfile = "hwp-scalar-v1" }, [],
                        ResolveOrigin: ResolveOrigin) { InternConstants = internConstants,
                            SharePureOperations = sharePureOperations, SimplifyPredicates = simplifyPredicates,
                            NarrowArithmetic = narrowArithmetic, ShareArithmetic = sharing,
                            BalancePredicates = balancePredicates });
                if (materialized.Design is not { Modules: [var combinational] })
                    return Refuse("Packed transition materialization refused: " + materialized.Refusal);

                List<HwNode> nodes = combinational.Nodes.Where(n => n is not HwOutputDriveNode).ToList();
                Dictionary<string, string> registerInputs = new Dictionary<string, string>(StringComparer.Ordinal);
                List<HwPortContract> ports = new List<HwPortContract>
                {
                    new(clock.ClockPort, HwPortDirection.Input, new(1), HwSignalKind.Clock),
                    new(clock.Reset.Signal, HwPortDirection.Input, new(1), HwSignalKind.Reset)
                };
                for (int i = 0; i < dataParameters.Length; i++)
                    ports.Add(new(orderedPorts[i], HwPortDirection.Input, ToHwirType(valueTypes[i])));
                foreach (string? name in enables.Order(StringComparer.Ordinal))
                    ports.Add(new(name, HwPortDirection.Input, new(1)));
                foreach (BehavioralStateEffects effect in transition.StateCommits)
                {
                    BehavioralHwirOutputBinding output = outputs[effect.Write.Incoming.Single().ResultOrdinal];
                    if (effect.Target is not { CurrentVersion: 0 } target || target.Id != output.ResultName ||
                        target.Type != effect.Write.Type || effect.Write.State != output.ResultName ||
                        effect.Write.Version != 1 || ToHwirType(effect.Write.Type) != output.Type)
                        return Refuse("Register binding differs from the typed BIR commit.");
                    HwOutputDriveNode drive = combinational.Nodes.OfType<HwOutputDriveNode>().Single(d => d.OutputPort == output.PortName);
                    string sourceField = selection.Fields[output.ResultOrdinal].FieldName;
                    string registerId = registerIds[sourceField];
                    HwBitVectorType type = output.Type;
                    registerInputs.Add(output.ResultName, drive.Value);
                    HwPackedRegisterControl? control = registerControls?[sourceField];
                    HwResetContract reset = control is null ? clock.Reset : clock.Reset with { Value = control.ResetBits };
                    nodes.Add(new HwRegisterNode(registerId, type, clock.ClockPort, drive.Value,
                        control?.EnablePort ?? enable, reset, drive.Origin, HwRegisterEnablePolicy.ResetDominatesHold));
                    nodes.Add(new HwOutputDriveNode("packed_output_" +
                        output.ResultOrdinal.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        output.PortName, registerId, drive.Origin));
                    ports.Add(new(output.PortName, HwPortDirection.Output, output.Type));
                }
                if (returnPort is not null)
                {
                    // Capture the value computed from the same pre-edge state as all next-state expressions.
                    HwOutputDriveNode drive = combinational.Nodes.OfType<HwOutputDriveNode>().Single(d => d.OutputPort == returnPort);
                    HwBitVectorType type = outputs[^1].Type;
                    string resultRegister = "packed_return_register";
                    while (reservedPorts.Contains(resultRegister) || nodes.Any(n => n.Id == resultRegister))
                        resultRegister += "_";
                    HwResetContract reset = clock.Reset with { Value = new string('0', type.Width) };
                    nodes.Add(new HwRegisterNode(resultRegister, type, clock.ClockPort, drive.Value, enable,
                        reset, drive.Origin, HwRegisterEnablePolicy.ResetDominatesHold));
                    nodes.Add(drive with { Value = resultRegister });
                    ports.Add(new(returnPort, HwPortDirection.Output, type));
                }
                HwHardwareContract contract = new HwHardwareContract(semanticId, HwModuleKind.Clocked, ports,
                    new(1, 1, clock.ClockPort), clock.Reset);
                HwModule module = new HwModule(clock.ModuleId, clock.ModuleId, ports, nodes, [], contract,
                    origin, ClockDomains: [new(clock.ClockPort, clock.Edge, clock.Reset.Signal)]);
                HwDesign candidate = new HwDesign("hwir/v0.1", module.Id, [module],
                    toolchain with { HardwareLanguageProfile = registerControls is null
                        ? "hwp-clocked-sync-enable-v1" : HwClockedProfiles.PerRegisterReset }, []);

                ClockedStateWriteV1[] stagedWrites = transition.StateCommits.Select(effect =>
                    new ClockedStateWriteV1(selection.MethodDocumentationId, sourceIdentityDigest,
                        effect.Write.State, effect.Write.Version, effect.Write.Type.ClrType,
                        Array.AsReadOnly(effect.Reads.Select(read => new ClockedStateReadV1(read.State,
                            read.Version, read.Value, read.Type.ClrType, read.Origin.Path,
                            read.Origin.Start, read.Origin.Length)).ToArray()),
                        Array.AsReadOnly(effect.Write.Incoming.Select(input =>
                            new ClockedStateInputV1(input.BlockId, input.Value)).ToArray()),
                        registerInputs[effect.Write.State])).ToArray();
                HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(candidate, cancellationToken);
                if (validation.Accepted) commits = Array.AsReadOnly(stagedWrites);
                return validation;
            }

            var baseline = Lower(shareArithmetic, out var baselineWrites);
            if (requirePair && baseline.Validated is { } first)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var alternative = Lower(true, out var sharedWrites);
                if (!alternative.Accepted || alternative.Validated is not { } second)
                    return alternative;
                if (!baselineWrites.Select(w => (w.State, w.Version, w.ClrType, w.SymbolDigest))
                    .SequenceEqual(sharedWrites.Select(w => (w.State, w.Version, w.ClrType, w.SymbolDigest))))
                    return Refuse("Packed variants disagree on register commit roots.");
                // Count logical operators only. A physical FU claim requires separate target evidence.
                static int OperatorCount(HwValidatedDesign graph) => graph.Design.Modules.Single().Nodes
                    .OfType<HwOperationNode>().Count(op => op.Opcode is "add" or "sub" or "mul" or "and" or "or" or "xor");
                if (OperatorCount(second) >= OperatorCount(first))
                    return Refuse("Resource sharing did not reduce the packed operator count.");
                shared = alternative;
            }
            writes = baselineWrites;
            return baseline;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException or
            KeyNotFoundException or FormatException or OverflowException)
        {
            return Refuse(ex.Message);
        }
    }

    private static bool ValidBits(string? value) =>
        value is { Length: > 0 and <= 64 } && value.All(bit => bit is '0' or '1');

    private static HwBitVectorType ToHwirType(Behavioral.BehavioralScalarType type) =>
        new(type.Width, type.IsSigned ? HwSignedness.Signed : HwSignedness.Unsigned);
}
