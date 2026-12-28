using System.Collections.Immutable;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn
{

public sealed record ProcessOpReaderEffect(int Order, string Kind, ushort Address, byte Value,
    string InputVersion, string? OutputVersion);

public sealed record ProcessOpSourceEffect(string OperationId, int Order, string Path, int Start, int Length, string SourceSha256, string Role);

public sealed record ProcessOpReaderSuccess(string BoundaryIdentity, string? CanonicalBirSha256,
    string FrozenImageSha256,
    ImmutableArray<ProcessOpReaderEffect> Effects, byte Opcode,
    string FetchValueId, string OpcodeConstantValueId, string InputMemoryVersion,
    string OutputMemoryVersion, ushort NextPc, int Cycles, ImmutableArray<byte> NextMemory,
    ImmutableArray<(ushort Address, byte Value)> Reads, (ushort Address, byte Value) Write)
{
    // Default means source evidence was not supplied by an admitted boundary.
    public ImmutableArray<ProcessOpSourceEffect> SourceEffects { get; init; }
}

public enum ProcessOpReaderRefusalCode
{
    Unspecified, MissingCanonicalBir, CanonicalDigestMismatch, IncompleteEnvelope,
    ImageMismatch, InvalidEffects, InvalidSourceOrigin, EvaluationRefused
}

public sealed record ProcessOpReaderRefusal(string Diagnostic)
{
    public ProcessOpReaderRefusalCode Code { get; init; } = ProcessOpReaderRefusalCode.Unspecified;
    public ProcessOpReaderSuccess? Success => null;
}

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Produces the typed ProcessOp envelope consumed by a semantic reader.</summary>
    public bool TryProduceProcessOpReaderResult(HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, byte accumulator,
        ReadOnlyMemory<byte> memory, out ProcessOpReaderSuccess? success,
        out ProcessOpReaderRefusal? refusal, CancellationToken token = default)
        => TryProduceProcessOpReaderResult(processOpSource, staSource, programCounter, accumulator,
            memory, ReadOnlyMemory<byte>.Empty, out success, out refusal, token);

    /// <summary>Produces a reader result after the caller supplies approved canonical BIR bytes.</summary>
    public bool TryProduceProcessOpReaderResult(HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, byte accumulator,
        ReadOnlyMemory<byte> memory, ReadOnlyMemory<byte> canonicalBirBytes,
        out ProcessOpReaderSuccess? success, out ProcessOpReaderRefusal? refusal,
        CancellationToken token = default)
        => TryProduceProcessOpReaderResult(processOpSource, staSource, programCounter, accumulator,
            memory, canonicalBirBytes, null, out success, out refusal, token);

    /// <summary>Produces a reader result and verifies an independently pinned canonical BIR SHA.</summary>
    public bool TryProduceProcessOpReaderResult(HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, byte accumulator,
        ReadOnlyMemory<byte> memory, ReadOnlyMemory<byte> canonicalBirBytes,
        string? expectedCanonicalBirSha256, out ProcessOpReaderSuccess? success,
        out ProcessOpReaderRefusal? refusal, CancellationToken token = default)
    {
        success = null;
        refusal = null;
        if (canonicalBirBytes.IsEmpty)
        {
            refusal = new ProcessOpReaderRefusal("ProcessOp reader requires approved canonical BIR bytes.") { Code = ProcessOpReaderRefusalCode.MissingCanonicalBir };
            return false;
        }
        if (!TryEvaluateProcessOp(processOpSource, staSource, programCounter, accumulator, memory,
                out ushort nextPc, out int cycles, out ImmutableArray<byte> nextMemory,
                out ImmutableArray<(ushort Address, byte Value)> reads,
                out (ushort Address, byte Value)? write, out string? diagnostic, token))
        {
            refusal = new ProcessOpReaderRefusal(diagnostic ?? "ProcessOp evaluation refused.") { Code = ProcessOpReaderRefusalCode.EvaluationRefused };
            return false;
        }

        return CreateProcessOpReaderResult(programCounter, memory, canonicalBirBytes,
            expectedCanonicalBirSha256, nextPc, cycles, nextMemory, reads, write, out success, out refusal);
    }

    internal static bool TryProducePreparedProcessOpReaderResult(
        BehavioralFunctionBoundary boundary, ushort programCounter, byte accumulator,
        ReadOnlyMemory<byte> memory, ReadOnlyMemory<byte> canonicalBirBytes,
        string? expectedCanonicalBirSha256, out ProcessOpReaderSuccess? success,
        out ProcessOpReaderRefusal? refusal, CancellationToken token = default)
    {
        success = null;
        refusal = null;
        token.ThrowIfCancellationRequested();
        if (canonicalBirBytes.IsEmpty)
        {
            refusal = new ProcessOpReaderRefusal("ProcessOp reader requires approved canonical BIR bytes.") { Code = ProcessOpReaderRefusalCode.MissingCanonicalBir };
            return false;
        }
        var failureCode = ProcessOpReaderRefusalCode.EvaluationRefused;
        try
        {
            ArgumentNullException.ThrowIfNull(boundary);
            failureCode = ProcessOpReaderRefusalCode.ImageMismatch;
            if (memory.Length != 65_536 || boundary.MemoryTargets.Count != 1 ||
                !boundary.MemoryTargets.Single().InitialElements.SequenceEqual(memory.ToArray().Select(value => (ulong)value)))
                throw new InvalidDataException("ProcessOp boundary image differs from the supplied image.");
            failureCode = ProcessOpReaderRefusalCode.EvaluationRefused;
            var result = BehavioralStateSnapshotTransitionInterpreter.EvaluateProcessOp(boundary, programCounter, accumulator);
            token.ThrowIfCancellationRequested();
            failureCode = ProcessOpReaderRefusalCode.InvalidEffects;
            var operations = boundary.MemoryOperations;
            if (operations is not [BehavioralMemoryReadOperation, BehavioralMemoryReadOperation,
                    BehavioralMemoryReadOperation, BehavioralMemoryWriteOperation])
                throw new InvalidDataException("ProcessOp source evidence requires three reads and one write.");
            failureCode = ProcessOpReaderRefusalCode.InvalidSourceOrigin;
            string[] ids = ["step.fetch-opcode", "sta.read-low", "sta.read-high", "sta.write-accumulator"];
            string[] roles = ["fetch", "read-low", "read-high", "write-accumulator"];
            var origins = ImmutableArray.CreateBuilder<ProcessOpSourceEffect>(4);
            var seen = new HashSet<(string Path, int Start, int Length)>();
            for (int i = 0; i < operations.Count; i++)
            {
                var op = operations[i];
                var origin = op.Origin;
                if (origin is null || string.IsNullOrWhiteSpace(origin.Path) || origin.Path.Contains('\\') ||
                    origin.Start < 0 || origin.Length <= 0 || origin.Start > int.MaxValue - origin.Length ||
                    origin.SourceSha256 is not { Length: 64 } ||
                    !origin.SourceSha256.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') ||
                    (i > 0 && op.Order <= operations[i - 1].Order) ||
                    !seen.Add((origin.Path, origin.Start, origin.Length)))
                    throw new InvalidDataException("ProcessOp source effect origin is missing, invalid or duplicated.");
                origins.Add(new(ids[i], op.Order, origin.Path, origin.Start, origin.Length, origin.SourceSha256, roles[i]));
            }
            failureCode = ProcessOpReaderRefusalCode.EvaluationRefused;
            if (!CreateProcessOpReaderResult(programCounter, memory, canonicalBirBytes,
                    expectedCanonicalBirSha256, result.NextPc, result.Cycles, result.NextMemory,
                    result.Reads, result.Write, out success, out refusal))
                return false;
            success = success! with { SourceEffects = origins.MoveToImmutable() };
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException
            or InvalidOperationException or OverflowException or KeyNotFoundException)
        {
            refusal = new ProcessOpReaderRefusal("FG-06 ProcessOp: " + error.Message) { Code = failureCode };
            return false;
        }
    }

    private static bool CreateProcessOpReaderResult(ushort programCounter, ReadOnlyMemory<byte> memory,
        ReadOnlyMemory<byte> canonicalBirBytes, string? expectedCanonicalBirSha256,
        ushort nextPc, int cycles, ImmutableArray<byte> nextMemory,
        ImmutableArray<(ushort Address, byte Value)> reads, (ushort Address, byte Value)? write,
        out ProcessOpReaderSuccess? success, out ProcessOpReaderRefusal? refusal)
    {
        success = null;
        refusal = null;
        if (write is not { } store || reads.Length != 3 || nextMemory.Length != 65_536)
        {
            refusal = new ProcessOpReaderRefusal("ProcessOp reader envelope is incomplete.") { Code = ProcessOpReaderRefusalCode.IncompleteEnvelope };
            return false;
        }

        string imageSha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(memory.Span));
        var effects = ImmutableArray.Create(
            new ProcessOpReaderEffect(1, "fetch", programCounter, memory.Span[programCounter], "mem_v0", null),
            new ProcessOpReaderEffect(3, "read-low", reads[1].Address, reads[1].Value, "mem_v0", null),
            new ProcessOpReaderEffect(4, "read-high", reads[2].Address, reads[2].Value, "mem_v0", null),
            new ProcessOpReaderEffect(5, "write-accumulator", store.Address, store.Value, "mem_v0", "mem_v1"));
        string boundaryIdentity = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(string.Join("|", new[] { imageSha }
                .Concat(effects.Select(effect => $"{effect.Order}:{effect.Kind}:{effect.Address:X4}:{effect.Value:X2}:{effect.InputVersion}:{effect.OutputVersion ?? "-"}"))))));
        string canonicalBirSha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(canonicalBirBytes.Span));
        if (expectedCanonicalBirSha256 is not null &&
            !string.Equals(canonicalBirSha, expectedCanonicalBirSha256, StringComparison.Ordinal))
        {
            refusal = new ProcessOpReaderRefusal("ProcessOp canonical BIR SHA does not match the approved digest.") { Code = ProcessOpReaderRefusalCode.CanonicalDigestMismatch };
            return false;
        }
        success = new ProcessOpReaderSuccess(boundaryIdentity, canonicalBirSha, imageSha, effects, 0x32, "step.opcode", "step.sta",
            "mem_v0", "mem_v1", nextPc, cycles, nextMemory, reads, store);
        return true;
    }

    /// <summary>
    /// Fetches one opcode from the pinned ProcessOp memory image and evaluates the
    /// existing STA BIR only for the 0x32 dispatch arm.
    /// </summary>
    public bool TryEvaluateProcessOp(HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, byte accumulator,
        ReadOnlyMemory<byte> memory, out ushort nextPc, out int cycles,
        out ImmutableArray<byte> nextMemory, out ImmutableArray<(ushort Address, byte Value)> reads,
        out (ushort Address, byte Value)? write, out string? refusal,
        CancellationToken token = default)
    {
        nextPc = programCounter;
        cycles = 0;
        nextMemory = [];
        reads = [];
        write = null;
        token.ThrowIfCancellationRequested();
        try
        {
            ArgumentNullException.ThrowIfNull(processOpSource);
            ArgumentNullException.ThrowIfNull(staSource);
            if (memory.Length != 65_536)
                throw new InvalidDataException("ProcessOp requires a 65536-byte image.");

            RoslynProjectCompilationNode? owner = inputs.CompileSourceNodes(token).SingleOrDefault(node =>
                node.Compilation.AssemblyName == processOpSource.Assembly &&
                node.PinnedTrees.ContainsKey(processOpSource.Path));
            if (owner is null || owner.Compilation.GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error))
                throw new InvalidDataException("ProcessOp requires a single compilable pinned owner.");

            if (staSource.Repository != processOpSource.Repository || staSource.Commit != processOpSource.Commit ||
                staSource.Assembly != processOpSource.Assembly || !owner.PinnedTrees.ContainsKey(staSource.Path))
                throw new InvalidDataException("ProcessOp and STA require the same pinned revision and compilation.");

            var resolver = new RoslynHardwareSymbolResolver();
            IMethodSymbol processOp = resolver.ResolveExactMethod(owner.Compilation, processOpSource);
            IMethodSymbol sta = ProcessOpSourceBinding.Bind(owner.Compilation, processOp, token);
            if (!SymbolEqualityComparer.Default.Equals(sta, resolver.ResolveExactMethod(owner.Compilation, staSource)))
                throw new InvalidDataException("The selected STA source differs from the 0x32 dispatch target.");

            var function = BuildPinnedProcessOp(owner.Compilation, processOp, sta, inputs.SourcePins(), memory, token);
            var result = BehavioralStateSnapshotTransitionInterpreter.EvaluateProcessOp(
                function, programCounter, accumulator);
            token.ThrowIfCancellationRequested();
            nextPc = result.NextPc;
            cycles = result.Cycles;
            nextMemory = result.NextMemory;
            reads = result.Reads;
            write = result.Write;
            refusal = null;
            return true;
        }
        catch (Exception error) when (error is RoslynHardwareResolutionException or InvalidDataException
            or ArgumentException or InvalidOperationException or OverflowException)
        {
            nextPc = programCounter;
            cycles = 0;
            nextMemory = [];
            reads = [];
            write = null;
            refusal = "FG-06 ProcessOp: " + error.Message;
            return false;
        }
    }

    internal static BehavioralFunctionBoundary BuildPinnedProcessOp(Compilation compilation,
        IMethodSymbol processOp, IMethodSymbol sta, IReadOnlyDictionary<string, string> pins,
        ReadOnlyMemory<byte> memory, CancellationToken token)
    {
            var edge = ProcessOpSourceBinding.BindEvidence(compilation, processOp, sta, pins, token);
            var image = memory.Span.ToArray().Select(value => (ulong)value).ToImmutableArray();
            var boundary = BuildSta(compilation, sta, pins, image, token);
            var declaration = (Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax)
                processOp.DeclaringSyntaxReferences.Single().GetSyntax(token);
            var dispatch = (Microsoft.CodeAnalysis.Operations.ISwitchExpressionOperation)
                (compilation.GetSemanticModel(declaration.SyntaxTree)
                    .GetOperation(declaration.ExpressionBody!.Expression, token)
                    ?? throw new InvalidDataException("Missing ProcessOp dispatch operation."));
            var staCall = dispatch.Arms.Select(arm => arm.Value)
                .OfType<Microsoft.CodeAnalysis.Operations.IInvocationOperation>()
                .Single(call => SymbolEqualityComparer.Default.Equals(call.TargetMethod, sta));
            if (!ReferenceEquals(staCall.Syntax.SyntaxTree, edge.Invocation.Syntax.SyntaxTree) ||
                staCall.Syntax.Span != edge.Invocation.Syntax.Span)
                throw new InvalidDataException("FG-02 ProcessOp dispatch invocation differs from its call edge.");
            var fetch = ((Microsoft.CodeAnalysis.CSharp.Syntax.SwitchExpressionSyntax)
                declaration.ExpressionBody!.Expression).GoverningExpression;
            string path = fetch.SyntaxTree.FilePath.Replace('\\', '/');
            if (!pins.TryGetValue(path, out string? pin))
                throw new InvalidDataException("Missing ProcessOp source pin.");
            var origin = new BehavioralMemoryOrigin(path, fetch.SpanStart, fetch.Span.Length, pin);
            return ComposeProcessOp(boundary, processOp, origin);
    }

    private static BehavioralFunctionBoundary ComposeProcessOp(BehavioralFunctionBoundary sta,
        IMethodSymbol process, BehavioralMemoryOrigin origin)
    {
        var block = sta.Body.Blocks.Single();
        var region = sta.MemoryTargets.Single();
        var state = sta.StateCommits.Single();
        var pc = state.Reads.Single(read => read.EffectOrder == 0);
        var a = state.Reads.Single(read => read != pc);
        var selector = state.Write.Incoming.Single();
        var next = selector with { EffectOrder = selector.EffectOrder + 2 };
        var location = new BehavioralOrigin(origin.Path, origin.Start, origin.Length);
        var fetch = new BehavioralMemoryReadOperation(1, block.Id, region.Id, pc.Value, 0, "step.opcode")
            { Origin = origin };
        var opcode = new BehavioralInstruction("step.sta", BehavioralOpcode.Constant, [],
            region.ElementType, 0x32, location);
        var guard = new BehavioralInstruction("step.accept", BehavioralOpcode.Equal,
            [fetch.ResultValueId, opcode.Result], new("bool", 1, false, true), null, location)
            { EffectOrder = 2 };
        var code = block.Instructions.Select(i => i with { EffectOrder = i.EffectOrder + 2 }).ToList();
        code.InsertRange(1, [opcode, guard]);
        return sta with
        {
            ExactSymbol = process.GetDocumentationCommentId()!,
            SemanticTextSha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(origin.SourceSha256 + sta.SemanticTextSha256))),
            Body = sta.Body with { Blocks = [block with { Instructions = code.AsReadOnly() }] },
            MemoryOperations = [fetch, .. sta.MemoryOperations.Select(m => m with { Order = m.Order + 2 })],
            Selectors = [sta.Selectors[0], next],
            StateCommits = [state with
            {
                Reads = [pc, a with { EffectOrder = a.EffectOrder + 2 }],
                Write = state.Write with { Incoming = [next] }
            }]
        };
    }
}
}

namespace CircuitWeave.Frontend.Roslyn.Behavioral
{
internal static partial class BehavioralStateSnapshotTransitionInterpreter
{
    // This local profile accepts only the freshly composed single-block CPU boundary.
    internal static (ushort NextPc, int Cycles, ImmutableArray<byte> NextMemory,
        ImmutableArray<(ushort Address, byte Value)> Reads, (ushort Address, byte Value) Write) EvaluateProcessOp(BehavioralFunctionBoundary function,
        ushort programCounter, byte accumulator)
    {
        var block = function.Body.Blocks.Single();
        var region = function.MemoryTargets.Single();
        var state = function.StateCommits.Single();
        if (function.MemoryOperations is not [BehavioralMemoryReadOperation fetch,
                BehavioralMemoryReadOperation low, BehavioralMemoryReadOperation high,
                BehavioralMemoryWriteOperation store] ||
            region.InitialElements.Length != 65536 || region.CurrentVersion != 0 ||
            function.MemoryOperations.Any(m => m.TargetId != region.Id || m.BlockId != block.Id ||
                m.InputVersion != 0) || store.OutputVersion != 1 ||
            fetch.IndexValueId != state.Reads[0].Value || fetch.Order != 1 ||
            low.Order <= 2 || high.Order <= low.Order || store.Order <= high.Order ||
            fetch.GuardValueId is not null || low.GuardValueId is not null ||
            high.GuardValueId is not null || store.GuardValueId is not null ||
            fetch.HoldValueId is not null || low.HoldValueId is not null || high.HoldValueId is not null ||
            state.Write.Incoming.Single().EffectOrder <= store.Order)
            throw new InvalidDataException("Invalid ordered ProcessOp memory boundary.");

        if (function.MemoryVersionIdentities.Count(identity =>
                identity.TargetId == region.Id && identity.Version == 0 && identity.SourceVersionId == "mem_v0") != 1 ||
            function.MemoryVersionIdentities.Count(identity =>
                identity.TargetId == region.Id && identity.Version == 1 && identity.SourceVersionId == "mem_v1") != 1 ||
            function.MemoryVersionIdentities.Count(identity => identity.TargetId == region.Id) != 2)
            throw new InvalidDataException("ProcessOp requires unique mem_v0 and mem_v1 identities.");

        if (block.Instructions.SingleOrDefault(i => i.Result == "step.sta") is not
                { Opcode: BehavioralOpcode.Constant, ConstantBits: var expected, Type.Width: 8, Type.IsSigned: false } ||
            expected != 0x32 ||
            block.Instructions.SingleOrDefault(i => i.Result == "step.accept") is not
                { Opcode: BehavioralOpcode.Equal, EffectOrder: 2, Type.IsBoolean: true,
                  Operands: [var opcodeValue, "step.sta"] } || opcodeValue != fetch.ResultValueId)
            throw new InvalidDataException("ProcessOp requires the exact opcode fetch and 0x32 guard.");

        var types = block.Instructions.ToDictionary(i => i.Result, i => i.Type);
        var values = new Dictionary<string, ulong>();
        var reads = ImmutableArray.CreateBuilder<(ushort Address, byte Value)>(3);
        int index = 0;
        (ushort Address, byte Value)? write = null;
        bool accepted = false;
        foreach (var instruction in block.Instructions)
        {
            while (index < function.MemoryOperations.Count &&
                function.MemoryOperations[index].Order < instruction.EffectOrder)
            {
                var effect = function.MemoryOperations[index++];
                var address = checked((ushort)values[effect.IndexValueId]);
                if (effect != fetch && !accepted)
                    throw new InvalidDataException("STA requires an accepted opcode.");
                if (effect is BehavioralMemoryReadOperation read)
                {
                    var value = checked((byte)region.InitialElements[address]);
                    types.Add(read.ResultValueId, region.ElementType);
                    values.Add(read.ResultValueId, value);
                    reads.Add((address, value));
                }
                else
                    write = (address, checked((byte)values[store.ValueId]));
            }

            if (!BehavioralScalarOperationRules.IsExecutableInstruction(instruction,
                instruction.Operands.Select(id => types[id]).ToArray()))
                throw new InvalidDataException("Invalid ProcessOp instruction.");
            ulong bits = instruction.Opcode switch
            {
                BehavioralOpcode.Argument when instruction.ArgumentOrdinal == 0 => programCounter,
                BehavioralOpcode.Argument when instruction.ArgumentOrdinal == 1 => accumulator,
                BehavioralOpcode.Constant => checked((ulong)instruction.ConstantBits!.Value),
                _ => EvaluateOperation(instruction, i => values[instruction.Operands[i]], types)
            };
            values.Add(instruction.Result, bits);
            if (instruction.Result == "step.accept")
            {
                if (bits != 1) throw new InvalidDataException("ProcessOp accepts only opcode 0x32.");
                accepted = true;
            }
        }

        if (index != function.MemoryOperations.Count || !accepted || write is not { } storeValue || reads.Count != 3)
            throw new InvalidDataException("Incomplete ProcessOp effects.");
        var pc = function.StateTargets[0];
        var a = function.StateTargets[1];
        var snapshot = new Dictionary<string, BehavioralStateSnapshotValue>
        {
            [pc.Id] = new(pc.Type, 0, programCounter),
            [a.Id] = new(a.Type, 0, accumulator)
        };
        var selector = state.Write.Incoming.Single();
        var commit = BehavioralStateSnapshotCommitter.TryCommit(snapshot,
            [new(state.Write.State, pc.CurrentVersion, state.Write.Version, state.Write.Type, values[selector.Value])]);
        if (!commit.Accepted) throw new InvalidDataException(commit.Refusal);
        var bytes = region.InitialElements.Select(value => checked((byte)value)).ToImmutableArray();
        return (checked((ushort)commit.Snapshot[pc.Id].Bits), checked((int)values[block.ReturnValues[0]]),
            bytes.SetItem(storeValue.Address, storeValue.Value), reads.MoveToImmutable(), storeValue);
    }
}
}
