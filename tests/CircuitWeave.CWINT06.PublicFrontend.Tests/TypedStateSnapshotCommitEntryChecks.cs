using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using CircuitWeave.Frontend.Roslyn.Behavioral;

internal static class TypedStateSnapshotCommitEntryChecks
{
    private const string Source = """
        public static class SnapshotCommitFixture
        {
            public static (ushort Count, byte Mix) Pair(bool increment, ushort count, byte mix)
            {
                ushort nextCount;
                byte nextMix;
                if (increment)
                {
                    nextCount = unchecked((ushort)(count + 3));
                    nextMix = unchecked((byte)(mix ^ (byte)count));
                }
                else
                {
                    nextCount = unchecked((ushort)(count + 1));
                    nextMix = unchecked((byte)(mix + 1));
                }
                return (nextCount, nextMix);
            }

            public static ushort ViaHelper(ushort value) => Increment(value);
            private static ushort Increment(ushort value) => unchecked((ushort)(value + 1));

            public static ushort OneBlock(ushort value)
            {
                ushort next = unchecked((ushort)(value + 1));
                return next;
            }

            public static ushort ThrowsOnZero(ushort value)
            {
                if (value == 0) throw new System.InvalidOperationException();
                return value;
            }
        }
        """;

    public static void Run()
    {
        MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("ProductionTypedSnapshotCommitEntry",
            [CSharpSyntaxTree.ParseText(Source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        if (compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            throw new InvalidOperationException("Independent typed snapshot source fixture did not compile.");
        IMethodSymbol method = compilation.GetTypeByMetadataName("SnapshotCommitFixture")!
            .GetMembers("Pair").OfType<IMethodSymbol>().Single();
        BehavioralFunctionBoundaryBuildResult build = new RoslynBehavioralScalarControlFlowBuilder()
            .BuildPureMultiResultAssignmentCfg(compilation, method);
        if (!build.Accepted || build.Boundary is null)
            throw new InvalidOperationException("Production common BIR builder refused snapshot CFG: " + build.RefusalReason);
        RoslynBehavioralScalarControlFlowBuilder scalarBuilder = new();
        foreach (string unsupportedBoundary in new[] { "ViaHelper", "ThrowsOnZero" })
        {
            IMethodSymbol unsupportedMethod = compilation.GetTypeByMetadataName("SnapshotCommitFixture")!
                .GetMembers(unsupportedBoundary).OfType<IMethodSymbol>().Single();
            if (scalarBuilder.BuildPureAssignmentCfg(compilation, unsupportedMethod).Accepted)
                throw new InvalidOperationException($"Production BIR builder silently accepted the unmodeled {unsupportedBoundary} boundary.");
        }
        BehavioralFunctionBoundary pure = build.Boundary with
        {
            Body = build.Boundary.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
        };
        BehavioralStateTarget[] targets =
        [
            new("state.count", pure.Results[0].Type, 20),
            new("state.mix", pure.Results[1].Type, 40)
        ];
        BehavioralFunctionBoundary bound = BehavioralStateEquation.BindPackedResults(pure, 1, targets,
            CancellationToken.None);
        BehavioralFunctionBodyBlock returnBlock = bound.Body.Blocks.Single(block =>
            block.TerminatorKind == BehavioralTerminatorKind.Return);
        BehavioralFunctionBoundary orderedBoundary = WithExplicitEffectOrder(bound);
        BehavioralStateTransitionProjectionResult orderedProjection =
            BehavioralStateTransitionEventProjector.Project(orderedBoundary);
        if (!orderedProjection.Accepted)
            throw new InvalidOperationException("Production typed BIR projector refused explicit order: " + orderedProjection.Refusal);
        if (BehavioralStateTransitionEventProjector.Project(orderedBoundary with { ExactSymbol = "" }).Accepted ||
            BehavioralStateTransitionEventProjector.Project(orderedBoundary with { ExactSymbol = " " }).Accepted ||
            BehavioralStateTransitionEventProjector.Project(orderedBoundary with
            {
                SemanticTextSha256 = new string('a', 63)
            }).Accepted ||
            BehavioralStateTransitionEventProjector.Project(orderedBoundary with
            {
                SemanticTextSha256 = new string('A', 64)
            }).Accepted ||
            BehavioralStateTransitionEventProjector.Project(orderedBoundary with
            {
                SemanticTextSha256 = new string('g', 64)
            }).Accepted)
            throw new InvalidOperationException("Production typed BIR projector accepted a missing symbol or malformed semantic-text digest.");
        if (orderedProjection.Blocks.Any(projected =>
            {
                BehavioralFunctionBodyBlock sourceBlock = orderedBoundary.Body.Blocks.Single(block =>
                    block.Id == projected.BlockId);
                BehavioralStateTransitionEvent[] effects = projected.Events.Where(item => item is
                    BehavioralStateReadEvent or BehavioralComputeEvent or BehavioralStateWriteEvent).ToArray();
                string[] expectedComputeOrder = sourceBlock.Instructions.Where(instruction => instruction.Opcode is not
                        (BehavioralOpcode.Argument or BehavioralOpcode.Constant))
                    .Select(instruction => instruction.Result).ToArray();
                string[] actualComputeOrder = effects.OfType<BehavioralComputeEvent>()
                    .Select(item => item.Result).ToArray();
                int lastRead = Array.FindLastIndex(effects, item => item is BehavioralStateReadEvent);
                int firstCompute = Array.FindIndex(effects, item => item is BehavioralComputeEvent);
                int lastCompute = Array.FindLastIndex(effects, item => item is BehavioralComputeEvent);
                int firstWrite = Array.FindIndex(effects, item => item is BehavioralStateWriteEvent);
                return !expectedComputeOrder.SequenceEqual(actualComputeOrder) ||
                    lastRead >= 0 && firstCompute >= 0 && lastRead > firstCompute ||
                    firstWrite >= 0 && lastCompute >= firstWrite;
            }))
            throw new InvalidOperationException("Production typed BIR projector emitted events in the wrong explicit order.");
        if (BehavioralStateTransitionEventProjector.Project(WithInvalidComputeEffectOrder(orderedBoundary)).Accepted)
            throw new InvalidOperationException("Production typed BIR projector accepted a duplicate compute order.");
        if (BehavioralStateTransitionEventProjector.Project(WithLateConsumedReadOrder(orderedBoundary)).Accepted)
            throw new InvalidOperationException("Production typed BIR projector accepted a state read ordered after its use.");
        IMethodSymbol oneBlockMethod = compilation.GetTypeByMetadataName("SnapshotCommitFixture")!
            .GetMembers("OneBlock").OfType<IMethodSymbol>().Single();
        BehavioralControlFlowIrResult oneBlockBuild = scalarBuilder.BuildPureAssignmentCfg(compilation, oneBlockMethod);
        if (!oneBlockBuild.Accepted || oneBlockBuild.Function is null)
            throw new InvalidOperationException("Production common BIR builder refused the single-block selector fixture.");
        BehavioralFunctionBoundary oneBlockPure = BehavioralFunctionBoundaryAdapter
            .FromScalarControlFlow(oneBlockBuild.Function) with
        {
            Body = BehavioralFunctionBoundaryAdapter.FromScalarControlFlow(oneBlockBuild.Function).Body with
            {
                EffectStatus = BehavioralFunctionEffectStatus.ProvenPure
            }
        };
        BehavioralStateTarget oneBlockTarget = new("state.value", oneBlockPure.Results[0].Type, 0);
        BehavioralFunctionBoundary oneBlockBound = BehavioralStateEquation.Bind(oneBlockPure,
            ["state.value"], [oneBlockTarget], "state.value") ??
            throw new InvalidOperationException("Typed single-block state binding was refused.");
        BehavioralFunctionBoundary nullBlockIdSelector = oneBlockBound with
        {
            Selectors = Array.AsReadOnly(oneBlockBound.Selectors.Select(selector => selector with
            {
                BlockId = null
            }).ToArray()),
            StateCommits = Array.AsReadOnly(oneBlockBound.StateCommits.Select(effects => effects with
            {
                Write = effects.Write with
                {
                    Incoming = Array.AsReadOnly(effects.Write.Incoming.Select(selector => selector with
                    {
                        BlockId = null
                    }).ToArray())
                }
            }).ToArray())
        };
        if (!BehavioralStateTransitionEventProjector.Project(WithExplicitEffectOrder(oneBlockBound)).Accepted ||
            !BehavioralStateTransitionEventProjector.Project(WithExplicitEffectOrder(nullBlockIdSelector)).Accepted)
            throw new InvalidOperationException("Single-block result selectors with explicit or omitted block identity were not bound to the exact return site.");
        BehavioralFunctionBoundary duplicateReturnSelector = oneBlockBound with
        {
            StateCommits = Array.AsReadOnly(oneBlockBound.StateCommits.Select(effects => effects with
            {
                Write = effects.Write with
                {
                    Incoming = Array.AsReadOnly(effects.Write.Incoming.Concat(effects.Write.Incoming).ToArray())
                }
            }).ToArray())
        };
        if (BehavioralStateTransitionEventProjector.Project(duplicateReturnSelector).Accepted)
            throw new InvalidOperationException("Single-block state-write selector duplication was accepted.");

        using var pe = new MemoryStream();
        if (!compilation.Emit(pe).Success)
            throw new InvalidOperationException("Independent compiled-C# snapshot oracle failed to emit.");
        var context = new AssemblyLoadContext("production-typed-snapshot-commit", isCollectible: true);
        int comparisons = 0;
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = context.LoadFromStream(stream);
            var pair = assembly.GetType("SnapshotCommitFixture")!.GetMethod("Pair")!
                .CreateDelegate<Func<bool, ushort, byte, (ushort Count, byte Mix)>>();
            var oneBlock = assembly.GetType("SnapshotCommitFixture")!.GetMethod("OneBlock")!
                .CreateDelegate<Func<ushort, ushort>>();
            ushort oneBlockInput = ushort.MaxValue;
            ushort oneBlockActual = oneBlock(oneBlockInput);
            ushort oneBlockExpected = unchecked((ushort)(oneBlockInput + 1));
            BehavioralFunctionBodyBlock oneBlockReturn = oneBlockBound.Body.Blocks.Single(block =>
                block.TerminatorKind == BehavioralTerminatorKind.Return);
            ImmutableDictionary<string, BehavioralStateSnapshotValue> oneBlockSnapshot =
                ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal)
                    .Add("state.value", new(oneBlockTarget.Type, 0, oneBlockInput));
            foreach (BehavioralFunctionBoundary selectorBoundary in new[] { oneBlockBound, nullBlockIdSelector })
            {
                BehavioralStateSnapshotCommitResult oneBlockCommit = BehavioralStateSnapshotCommitter.TryCommitReturn(
                    selectorBoundary, oneBlockSnapshot, oneBlockReturn.Id,
                    [new(0, selectorBoundary.Results[0].Type, oneBlockActual)]);
                if (oneBlockActual != oneBlockExpected || !oneBlockCommit.Accepted ||
                    oneBlockCommit.Snapshot["state.value"] !=
                    new BehavioralStateSnapshotValue(oneBlockTarget.Type, 1, oneBlockExpected) ||
                    oneBlockSnapshot["state.value"].Bits != oneBlockInput)
                    throw new InvalidOperationException("Single-block explicit/null selector identity failed the compiled-C# snapshot commit oracle.");
            }
            foreach (ushort count in new ushort[] { 0, 1, 0x7fff, 0xfffe, ushort.MaxValue })
            foreach (bool increment in new[] { false, true })
            {
                byte mix = (byte)(count >> 8);
                (ushort Count, byte Mix) actual = pair(increment, count, mix);
                (ushort Count, byte Mix) expected = increment
                    ? (unchecked((ushort)(count + 3)), unchecked((byte)(mix ^ (byte)count)))
                    : (unchecked((ushort)(count + 1)), unchecked((byte)(mix + 1)));
                ImmutableDictionary<string, BehavioralStateSnapshotValue> snapshot =
                    ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal)
                        .Add("state.count", new(targets[0].Type, 20, count))
                        .Add("state.mix", new(targets[1].Type, 40, mix));
                BehavioralStateResultValue[] results =
                [new(0, bound.Results[0].Type, actual.Count), new(1, bound.Results[1].Type, actual.Mix)];
                BehavioralStateSnapshotCommitResult commit = BehavioralStateSnapshotCommitter.TryCommitReturn(
                    bound, snapshot, returnBlock.Id, results);
                if (actual != expected || !commit.Accepted ||
                    commit.Snapshot["state.count"] != new BehavioralStateSnapshotValue(targets[0].Type, 21, expected.Count) ||
                    commit.Snapshot["state.mix"] != new BehavioralStateSnapshotValue(targets[1].Type, 41, expected.Mix) ||
                    snapshot["state.count"].Bits != count || snapshot["state.mix"].Bits != mix)
                    throw new InvalidOperationException("Production typed BIR return commit diverged from compiled C# oracle.");
                comparisons++;

                if (comparisons == 1)
                {
                    BehavioralFunctionBoundary reorderedResults = bound with
                    {
                        Results = bound.Results.Reverse().ToArray()
                    };
                    if (BehavioralStateTransitionEventProjector.Project(reorderedResults).Accepted ||
                        BehavioralStateSnapshotCommitter.TryCommitReturn(reorderedResults, snapshot,
                            returnBlock.Id, results).Accepted ||
                        BehavioralStateCommitterDuplicateBlock(bound, snapshot, returnBlock.Id, results) ||
                        BehavioralStateSnapshotCommitter.TryCommitReturn(bound, snapshot.SetItem("state.count",
                            new(targets[0].Type, 19, count)), returnBlock.Id, results).Accepted ||
                        BehavioralStateSnapshotCommitter.TryCommitReturn(bound, snapshot.SetItem("state.mix",
                            new(targets[1].Type, 39, mix)), returnBlock.Id, results).Accepted ||
                        BehavioralStateSnapshotCommitter.TryCommitReturn(bound, snapshot, "entry", results).Accepted ||
                        BehavioralStateSnapshotCommitter.TryCommitReturn(bound, snapshot, returnBlock.Id,
                            [results[0]]).Accepted)
                        throw new InvalidOperationException("Production typed BIR commit accepted a malformed boundary/result/snapshot mutation.");
                    if (BehavioralCommitterBlockArgumentEdgeSet(bound) ||
                        BehavioralCommitterBlockArgumentType(bound) ||
                        BehavioralCommitterBlockArgumentAvailability(bound) ||
                        BehavioralCommitterNullSsaOperand(bound) ||
                        BehavioralCommitterOperationSignature(bound) ||
                        BehavioralCommitterConstantMetadata(bound) ||
                        BehavioralCommitterOriginMetadata(bound) ||
                        !BehavioralCommitterBlockArgumentOrder(bound) ||
                        BehavioralStateTransitionEventProjector.Project(bound with
                        {
                            StateTargets = [targets[0]]
                        }).Accepted ||
                        BehavioralStateTransitionEventProjector.Project(bound with
                        {
                            StateTargets = [targets[0], targets[1] with { CurrentVersion = 39 }]
                        }).Accepted ||
                        BehavioralStateTransitionEventProjector.Project(bound with
                        {
                            MemoryOperations = [new BehavioralMemoryReadOperation(0,
                                bound.Body.EntryBlock, "mem", "missing.index", 0, "missing.read")]
                        }).Accepted ||
                        BehavioralStateTransitionEventProjector.Project(bound with
                        {
                            MemoryTargets = [new BehavioralMemoryRegionTarget("mem", "region",
                                new BehavioralScalarType("byte", 8, false, false), 4, 0, 0)]
                        }).Accepted)
                        throw new InvalidOperationException("Production typed BIR projector accepted a malformed phi edge mutation.");
                    if (BehavioralStateSnapshotCommitter.TryCommitReturn(bound, snapshot, returnBlock.Id,
                            [results[0], results[0]]).Accepted ||
                        BehavioralStateSnapshotCommitter.TryCommitReturn(bound, snapshot, returnBlock.Id,
                            [results[0], results[1] with { Bits = 256 }]).Accepted ||
                        snapshot["state.count"].Bits != count || snapshot["state.mix"].Bits != mix)
                        throw new InvalidOperationException("Production typed BIR commit accepted a duplicate ordinal or out-of-width result, or mutated its input snapshot.");
                }
            }
            BehavioralFunctionBoundary missingSelector = bound with
            {
                Selectors = bound.Selectors.Skip(1).ToArray()
            };
            BehavioralFunctionBoundary wrongSelectorValue = bound with
            {
                Selectors = bound.Selectors.Select((selector, index) => index == 0
                    ? selector with { Value = "missing.return.value" } : selector).ToArray()
            };
            BehavioralFunctionBoundary duplicateSelectors = bound with
            {
                Selectors = Enumerable.Repeat(bound.Selectors[0], bound.Selectors.Count).ToArray()
            };
            BehavioralFunctionBoundary blankResultName = bound with
            {
                Results = bound.Results.Select((result, index) => index == 0
                    ? result with { Name = " " } : result).ToArray()
            };
            BehavioralFunctionBoundary duplicateResultName = bound with
            {
                Results = bound.Results.Select((result, index) => index == 1
                    ? result with { Name = bound.Results[0].Name } : result).ToArray()
            };
            if (BehavioralStateTransitionEventProjector.Project(missingSelector).Accepted ||
                BehavioralStateTransitionEventProjector.Project(wrongSelectorValue).Accepted ||
                BehavioralStateTransitionEventProjector.Project(duplicateSelectors).Accepted ||
                BehavioralStateTransitionEventProjector.Project(blankResultName).Accepted ||
                BehavioralStateTransitionEventProjector.Project(duplicateResultName).Accepted)
                throw new InvalidOperationException("Production typed BIR projector accepted an incomplete selector or invalid result identity.");
        }
        finally { context.Unload(); }

        Console.WriteLine($"ProductionAssembly typed BIR return-to-snapshot commit PASS; oracleComparisons={comparisons}; " +
            "writes=count@20->21/mix@40->41; refusals=reorderedResults/duplicateBlock/staleRead/staleWrite/nonReturn/incompleteResults; " +
            "refusals=missingSymbol/malformedSemanticSha/duplicateOrdinal/outOfWidthResult/unchangedInputSnapshot/phiMissingEdge/phiWrongType/phiUnavailableEdge/nullOperand/operationSignature/outOfWidthConstant/nonconstantBits/nonargumentOrdinal/romPayloadMetadata/conversionKind/nullOrigin/nullOriginPath/negativeOriginSpan/overflowingOriginSpan/memoryOperation/memoryTarget/functionSelectorMissing/functionSelectorValue/functionSelectorDuplicate; " +
            "refusals=blankResultName/duplicateResultName; " +
            "orderedReadComputeWrite=PASS/duplicateOrderAndReadAfterUse=refused; " +
            "singleBlockSelectorIds=explicit/null; " +
            "singleBlockDuplicateWriteSelector=refused; " +
            "unmodeledHelperAndThrowBoundaries=refused; " +
            "productionAdmission=NotAdmitted; RTL=NotRun.");
    }

    private static BehavioralFunctionBoundary WithExplicitEffectOrder(BehavioralFunctionBoundary boundary)
    {
        BehavioralReadState[] uniqueReads = boundary.StateCommits.SelectMany(effects => effects.Reads)
            .DistinctBy(read => read.Value, StringComparer.Ordinal).ToArray();
        Dictionary<string, int> readOrders = new(StringComparer.Ordinal);
        BehavioralFunctionBodyBlock[] blocks = boundary.Body.Blocks.Select(block =>
        {
            int order = 0;
            HashSet<string> formalIds = block.Instructions.Where(instruction =>
                    instruction.Opcode == BehavioralOpcode.Argument)
                .Select(instruction => instruction.Result).ToHashSet(StringComparer.Ordinal);
            foreach (BehavioralReadState read in uniqueReads.Where(read => formalIds.Contains(read.Value)))
                readOrders.Add(read.Value, order++);
            BehavioralInstruction[] instructions = block.Instructions.Select(instruction =>
                instruction.Opcode is BehavioralOpcode.Argument or BehavioralOpcode.Constant
                    ? instruction with { EffectOrder = null }
                    : instruction with { EffectOrder = order++ }).ToArray();
            return block with { Instructions = Array.AsReadOnly(instructions) };
        }).ToArray();
        BehavioralFunctionBodyBlock[] returnBlocks = blocks.Where(block =>
            block.TerminatorKind == BehavioralTerminatorKind.Return).ToArray();
        BehavioralStateEffects[] commits = boundary.StateCommits.Select((effects, writeOrdinal) =>
        {
            BehavioralReadState[] orderedReads = effects.Reads.Select(read => read with
            {
                EffectOrder = readOrders[read.Value]
            }).ToArray();
            BehavioralFunctionResultSelector[] orderedSelectors = effects.Write.Incoming.Select(selector =>
            {
                BehavioralFunctionBodyBlock block = returnBlocks.Single(candidate =>
                    selector.BlockId == candidate.Id || selector.BlockId is null && returnBlocks.Length == 1);
                HashSet<string> formalIds = block.Instructions.Where(instruction =>
                        instruction.Opcode == BehavioralOpcode.Argument)
                    .Select(instruction => instruction.Result).ToHashSet(StringComparer.Ordinal);
                int readCount = uniqueReads.Count(read => formalIds.Contains(read.Value));
                int computeCount = block.Instructions.Count(instruction => instruction.Opcode is not
                    (BehavioralOpcode.Argument or BehavioralOpcode.Constant));
                return selector with { EffectOrder = readCount + computeCount + writeOrdinal };
            }).ToArray();
            return effects with
            {
                Reads = Array.AsReadOnly(orderedReads),
                Write = effects.Write with { Incoming = Array.AsReadOnly(orderedSelectors) }
            };
        }).ToArray();
        return boundary with
        {
            Body = boundary.Body with { Blocks = Array.AsReadOnly(blocks) },
            StateCommits = Array.AsReadOnly(commits)
        };
    }

    private static BehavioralFunctionBoundary WithInvalidComputeEffectOrder(BehavioralFunctionBoundary boundary)
    {
        BehavioralFunctionBodyBlock target = boundary.Body.Blocks.First(block =>
            block.Instructions.Count(instruction => instruction.EffectOrder is not null) > 1);
        int first = target.Instructions.First(instruction => instruction.EffectOrder is not null).EffectOrder!.Value;
        bool seen = false;
        BehavioralInstruction[] instructions = target.Instructions.Select(instruction =>
        {
            if (instruction.EffectOrder is null) return instruction;
            if (!seen) { seen = true; return instruction; }
            return instruction with { EffectOrder = first };
        }).ToArray();
        return boundary with
        {
            Body = boundary.Body with
            {
                Blocks = Array.AsReadOnly(boundary.Body.Blocks.Select(block => block.Id == target.Id
                    ? block with { Instructions = Array.AsReadOnly(instructions) } : block).ToArray())
            }
        };
    }

    private static BehavioralFunctionBoundary WithLateConsumedReadOrder(BehavioralFunctionBoundary boundary)
    {
        HashSet<string> operands = boundary.Body.Blocks.SelectMany(block => block.Instructions)
            .SelectMany(instruction => instruction.Operands).ToHashSet(StringComparer.Ordinal);
        BehavioralStateEffects owner = boundary.StateCommits.First(effects =>
            effects.Reads.Any(read => operands.Contains(read.Value)));
        string value = owner.Reads.First(read => operands.Contains(read.Value)).Value;
        BehavioralStateEffects[] commits = boundary.StateCommits.Select(effects => effects == owner
            ? effects with
            {
                Reads = Array.AsReadOnly(effects.Reads.Select(read => read.Value == value
                    ? read with { EffectOrder = int.MaxValue } : read).ToArray())
            }
            : effects).ToArray();
        return boundary with { StateCommits = Array.AsReadOnly(commits) };
    }

    private static bool BehavioralStateCommitterDuplicateBlock(BehavioralFunctionBoundary bound,
        IReadOnlyDictionary<string, BehavioralStateSnapshotValue> snapshot, string returnBlockId,
        IReadOnlyList<BehavioralStateResultValue> results)
    {
        BehavioralFunctionBoundary duplicateBlocks = bound with
        {
            Body = bound.Body with
            {
                Blocks = bound.Body.Blocks.Select((block, index) => index == 1
                    ? block with { Id = bound.Body.Blocks[0].Id } : block).ToArray()
            }
        };
        return BehavioralStateSnapshotCommitter.TryCommitReturn(duplicateBlocks, snapshot, returnBlockId, results)
            .Accepted;
    }

    private static bool BehavioralCommitterBlockArgumentEdgeSet(BehavioralFunctionBoundary bound)
    {
        BehavioralBlockArgument argument = bound.Body.BlockArguments.First();
        var incoming = argument.IncomingByPredecessor.Skip(1)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        BehavioralFunctionBoundary malformed = WithBlockArgument(bound, argument with
        {
            IncomingByPredecessor = incoming
        });
        return BehavioralStateTransitionEventProjector.Project(malformed).Accepted;
    }

    private static bool BehavioralCommitterBlockArgumentType(BehavioralFunctionBoundary bound)
    {
        BehavioralBlockArgument argument = bound.Body.BlockArguments.First();
        string boolValue = bound.Body.Blocks.SelectMany(block => block.Instructions)
            .Single(instruction => instruction.Opcode == BehavioralOpcode.Argument &&
                instruction.ArgumentOrdinal == 0).Result;
        string firstPredecessor = argument.IncomingByPredecessor.Keys.First();
        Dictionary<string, string> incoming = argument.IncomingByPredecessor.ToDictionary(
            pair => pair.Key, pair => pair.Key == firstPredecessor ? boolValue : pair.Value,
            StringComparer.Ordinal);
        return BehavioralStateTransitionEventProjector.Project(WithBlockArgument(bound, argument with
        {
            IncomingByPredecessor = incoming
        })).Accepted;
    }

    private static bool BehavioralCommitterBlockArgumentAvailability(BehavioralFunctionBoundary bound)
    {
        BehavioralBlockArgument argument = bound.Body.BlockArguments.First();
        string firstValue = argument.IncomingByPredecessor.Values.First();
        Dictionary<string, string> incoming = argument.IncomingByPredecessor.Keys.ToDictionary(
            predecessor => predecessor, _ => firstValue, StringComparer.Ordinal);
        return BehavioralStateTransitionEventProjector.Project(WithBlockArgument(bound, argument with
        {
            IncomingByPredecessor = incoming
        })).Accepted;
    }

    private static bool BehavioralCommitterNullSsaOperand(BehavioralFunctionBoundary bound)
    {
        BehavioralFunctionBodyBlock block = bound.Body.Blocks.First(candidate =>
            candidate.Instructions.Any(instruction => instruction.Operands.Count > 0));
        BehavioralFunctionBodyBlock malformedBlock = block with
        {
            Instructions = block.Instructions.Select(instruction => instruction.Operands.Count > 0
                ? instruction with { Operands = [null!] } : instruction).ToArray()
        };
        BehavioralFunctionBoundary malformed = bound with
        {
            Body = bound.Body with { Blocks = bound.Body.Blocks.Select(candidate =>
                candidate.Id == block.Id ? malformedBlock : candidate).ToArray() }
        };
        return BehavioralStateTransitionEventProjector.Project(malformed).Accepted;
    }

    private static bool BehavioralCommitterOperationSignature(BehavioralFunctionBoundary bound)
    {
        BehavioralFunctionBodyBlock block = bound.Body.Blocks.First(candidate =>
            candidate.Instructions.Any(instruction => instruction.Opcode == BehavioralOpcode.Add));
        BehavioralInstruction add = block.Instructions.First(instruction => instruction.Opcode == BehavioralOpcode.Add);
        BehavioralFunctionBodyBlock malformedBlock = block with
        {
            Instructions = block.Instructions.Select(instruction => instruction.Result == add.Result
                ? instruction with { Opcode = BehavioralOpcode.Equal }
                : instruction).ToArray()
        };
        BehavioralFunctionBoundary malformed = bound with
        {
            Body = bound.Body with { Blocks = bound.Body.Blocks.Select(candidate =>
                candidate.Id == block.Id ? malformedBlock : candidate).ToArray() }
        };
        return BehavioralStateTransitionEventProjector.Project(malformed).Accepted;
    }

    private static bool BehavioralCommitterConstantMetadata(BehavioralFunctionBoundary bound)
    {
        BehavioralFunctionBodyBlock block = bound.Body.Blocks.First(candidate =>
            candidate.Instructions.Any(instruction => instruction.Opcode == BehavioralOpcode.Constant));
        BehavioralInstruction constant = block.Instructions.First(instruction =>
            instruction.Opcode == BehavioralOpcode.Constant);

        bool Refused(BehavioralInstruction original, BehavioralInstruction mutation)
        {
            BehavioralFunctionBodyBlock owner = bound.Body.Blocks.Single(candidate =>
                candidate.Instructions.Any(instruction => instruction.Result == original.Result));
            BehavioralFunctionBodyBlock malformedBlock = owner with
            {
                Instructions = owner.Instructions.Select(instruction => instruction.Result == original.Result
                    ? mutation : instruction).ToArray()
            };
            BehavioralFunctionBoundary malformed = bound with
            {
                Body = bound.Body with { Blocks = bound.Body.Blocks.Select(candidate =>
                    candidate.Id == owner.Id ? malformedBlock : candidate).ToArray() }
            };
            return !BehavioralStateTransitionEventProjector.Project(malformed).Accepted;
        }

        if (!Refused(constant, constant with
            {
                ConstantBits = System.Numerics.BigInteger.One << constant.Type.Width
            })) return true;

        BehavioralInstruction add = bound.Body.Blocks.SelectMany(candidate => candidate.Instructions)
            .First(instruction => instruction.Opcode == BehavioralOpcode.Add);
        if (!Refused(add, add with { ConstantBits = System.Numerics.BigInteger.Zero }) ||
            !Refused(add, add with { ArgumentOrdinal = 0 }) ||
            !Refused(add, add with { RomWords = [System.Numerics.BigInteger.Zero] }))
            return true;

        BehavioralInstruction conversion = bound.Body.Blocks.SelectMany(candidate => candidate.Instructions)
            .First(instruction => instruction.Opcode == BehavioralOpcode.Convert);
        return !Refused(conversion, conversion with { ConversionKind = (BehavioralConversionKind)999 });
    }

    private static bool BehavioralCommitterOriginMetadata(BehavioralFunctionBoundary bound)
    {
        BehavioralInstruction instruction = bound.Body.Blocks.SelectMany(block => block.Instructions).First();
        bool Refused(BehavioralOrigin origin)
        {
            BehavioralFunctionBodyBlock owner = bound.Body.Blocks.Single(candidate =>
                candidate.Instructions.Any(item => item.Result == instruction.Result));
            BehavioralFunctionBodyBlock malformedBlock = owner with
            {
                Instructions = owner.Instructions.Select(item => item.Result == instruction.Result
                    ? item with { Origin = origin } : item).ToArray()
            };
            BehavioralFunctionBoundary malformed = bound with
            {
                Body = bound.Body with { Blocks = bound.Body.Blocks.Select(candidate =>
                    candidate.Id == owner.Id ? malformedBlock : candidate).ToArray() }
            };
            return !BehavioralStateTransitionEventProjector.Project(malformed).Accepted;
        }

        return !Refused(null!) || !Refused(new(null!, 0, instruction.Origin.Length)) ||
            !Refused(instruction.Origin with { Start = -1 }) ||
            !Refused(instruction.Origin with { Length = -1 }) ||
            !Refused(instruction.Origin with { Start = int.MaxValue, Length = 1 });
    }

    private static bool BehavioralCommitterBlockArgumentOrder(BehavioralFunctionBoundary bound) =>
        BehavioralStateTransitionEventProjector.Project(bound with
        {
            Body = bound.Body with { BlockArguments = bound.Body.BlockArguments.Reverse().ToArray() }
        }).Accepted;

    private static BehavioralFunctionBoundary WithBlockArgument(BehavioralFunctionBoundary boundary,
        BehavioralBlockArgument replacement) => boundary with
    {
        Body = boundary.Body with
        {
            BlockArguments = boundary.Body.BlockArguments.Select(argument => argument.Id == replacement.Id
                ? replacement : argument).ToArray()
        }
    };
}
