using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.Verification.Scheduling;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

internal static class Fg05_06SemCurrentChecks
{
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static Task Run(bool stopAfterProcessOp = false, bool stopAfterPreparedStage = false,
        bool stopAfterWrapSelfOverwrite = false, bool stopAfterSnapshotCapability = false,
        bool stopAfterSourceIdCollision = false, bool stopAfterSchedulerDiagnostic = false,
        bool stopAfterAdmissionPinNulls = false, bool stopAfterOracleBridge = false,
        bool stopAfterScheduleGuardMutations = false)
    {
        Fg01ProcessEdgeChecks.Run();
        Fg02BoundaryMutationChecks.Run();
        string sample = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "../../../../../../CircuitWeave-Studio-main/samples/Actual8080/source/emu8080.Core"));
        if (!Directory.Exists(sample))
            sample = @"C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\source\emu8080.Core";
        string[] names = ["Bus.cs", "Cpu.cs", "Flags.cs", "Memory.cs", "OpcodeFetch.cs", "Ops.cs", "Registers.cs", "Utils.cs"];
        var sourceRows = names.Select(name =>
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(sample, name));
            return (name, bytes, Sha(bytes));
        }).ToArray();
        var references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
            .Split(Path.PathSeparator).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path =>
            {
                byte[] bytes = File.ReadAllBytes(path);
                return ("refs/" + Path.GetFileName(path), bytes, Sha(bytes));
            }).OrderBy(row => row.Item1, StringComparer.Ordinal).ToArray();
        const string repo = "urn:circuitweave:actual8080-local-test";
        const string commit = "c9c5777534fb3bba6b8239f8d1759901ca399175";

        HardwareBindingSource Source(string path, string type, string member, string[] parameters, string result)
        {
            var input = new PinnedRoslynCandidateInputs(path, "emu8080.Core", sourceRows, references,
                configuration: "ExplicitFilesOnly", languageVersion: "15.0", outputType: "Library");
            return input.DescribeSource(repo, commit, type, member, parameters, result);
        }

        var step = Source("Cpu.cs", "emu8080.Core.Cpu", "Step", ["emu8080.Core.Memory"], "System.Int32");
        var process = Source("Cpu.cs", "emu8080.Core.Cpu", "ProcessOp",
            ["emu8080.Core.Memory", "System.UInt16"], "System.Int32");
        var sta = Source("Ops.cs", "emu8080.Core.Ops", "STA",
            ["emu8080.Core.Memory", "emu8080.Core.Cpu"], "System.Int32");
        var all = new PinnedRoslynCandidateInputs("Cpu.cs", "emu8080.Core", sourceRows, references,
            configuration: "ExplicitFilesOnly", languageVersion: "15.0", outputType: "Library");
        var frontend = new BoundedRoslynHardwareFrontend(all);

        if (stopAfterSourceIdCollision)
        {
            byte[] collisionImage = new byte[65_536];
            collisionImage[0x0100] = 0x32; collisionImage[0x0101] = 0x10; collisionImage[0x0102] = 0x20;
            StepMemoryBirProjection original = frontend.InspectStepMemoryBir(step, process, sta, 0x0100, collisionImage);
            var twinRows = sourceRows.Select(row =>
                (name: row.name == "Memory.cs" ? "MemoryTwin.cs" : row.name, bytes: row.bytes, sha: row.Item3)).ToArray();
            var twinInputs = new PinnedRoslynCandidateInputs("Cpu.cs", "emu8080.Core", twinRows, references,
                configuration: "ExplicitFilesOnly", languageVersion: "15.0", outputType: "Library");
            HardwareBindingSource TwinSource(string path, string type, string member, string[] parameters, string result) =>
                twinInputs.DescribeSource(repo, commit, type, member, parameters, result);
            var twinStep = TwinSource("Cpu.cs", "emu8080.Core.Cpu", "Step", ["emu8080.Core.Memory"], "System.Int32");
            var twinProcess = TwinSource("Cpu.cs", "emu8080.Core.Cpu", "ProcessOp",
                ["emu8080.Core.Memory", "System.UInt16"], "System.Int32");
            var twinSta = TwinSource("Ops.cs", "emu8080.Core.Ops", "STA",
                ["emu8080.Core.Memory", "emu8080.Core.Cpu"], "System.Int32");
            StepMemoryBirProjection twin = new BoundedRoslynHardwareFrontend(twinInputs)
                .InspectStepMemoryBir(twinStep, twinProcess, twinSta, 0x0100, collisionImage);
            StepMemoryBirEffect[] originalReads = original.Effects.Where(effect => effect.OperationId is "sta.read-low" or "sta.read-high").ToArray();
            StepMemoryBirEffect[] twinReads = twin.Effects.Where(effect => effect.OperationId is "sta.read-low" or "sta.read-high").ToArray();
            if (originalReads.Length != 2 || twinReads.Length != 2 ||
                original.SourceRegionId != twin.SourceRegionId ||
                originalReads.Zip(twinReads).Any(pair => pair.First.SourceEffectId != pair.Second.SourceEffectId ||
                    pair.First.SourcePath == pair.Second.SourcePath || pair.First.SourceSha256 != pair.Second.SourceSha256 ||
                    pair.First.SourceStart != pair.Second.SourceStart || pair.First.SourceLength != pair.Second.SourceLength))
                throw new InvalidOperationException("Expected identical source-effect IDs across exact-byte copies at distinct pinned paths.");
            var originalPins = all.SourceFilePins().Where(pin => original.Effects.Any(effect => effect.SourcePath == pin.Path)).ToArray();
            var twinPins = twinInputs.SourceFilePins().Where(pin => twin.Effects.Any(effect => effect.SourcePath == pin.Path)).ToArray();
            if (!StepMemorySourceSyntaxPins.Matches(originalPins, original.Effects, default) ||
                !StepMemorySourceSyntaxPins.Matches(twinPins, twin.Effects, default) ||
                StepMemorySourceSyntaxPins.Matches(originalPins, twin.Effects, default) ||
                StepMemorySourceSyntaxPins.Matches(twinPins, original.Effects, default))
                throw new InvalidOperationException("Per-path syntax pins did not distinguish colliding SourceEffectId values.");
            Console.WriteLine($"FG04 SourceEffectId cross-path collision reproduced; low={originalReads[0].SourceEffectId} " +
                $"paths={originalReads[0].SourcePath}/{twinReads[0].SourcePath} span={originalReads[0].SourceStart}+{originalReads[0].SourceLength}; " +
                $"high={originalReads[1].SourceEffectId} paths={originalReads[1].SourcePath}/{twinReads[1].SourcePath} " +
                $"span={originalReads[1].SourceStart}+{originalReads[1].SourceLength}; per-path syntax pins distinguish; consumer admission not exercised.");
            return Task.CompletedTask;
        }

        if (stopAfterSnapshotCapability)
        {
            var emptyAttempt = frontend.InspectCpuRuntimeSnapshotCapability(Guid.Empty, step, process, sta);
            var noProvider = frontend.InspectCpuRuntimeSnapshotCapability(Guid.NewGuid(), step, process, sta);
            if (emptyAttempt.Accepted || emptyAttempt.RefusalCode != "FG03-SNAPSHOT-ATTEMPT" ||
                emptyAttempt.Projection is not null || string.IsNullOrWhiteSpace(emptyAttempt.RefusalReason) ||
                noProvider.Accepted || noProvider.RefusalCode != "FG03-SNAPSHOT-UNAVAILABLE" ||
                noProvider.Projection is not null || string.IsNullOrWhiteSpace(noProvider.RefusalReason))
                throw new InvalidOperationException("CPU runtime snapshot capability must fail closed for empty attempt and absent provider.");
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            bool cancellationObserved = false;
            try
            {
                _ = frontend.InspectCpuRuntimeSnapshotCapability(Guid.Empty, step, process, sta, cancelled.Token);
            }
            catch (OperationCanceledException) { cancellationObserved = true; }
            if (!cancellationObserved)
                throw new InvalidOperationException("Pre-cancelled CPU snapshot capability probe did not observe cancellation.");
            byte[] admittedImage = new byte[65_536];
            admittedImage[0x0100] = 0x32; admittedImage[0x0101] = 0x10; admittedImage[0x0102] = 0x20;
            var emptyAttemptResult = frontend.EvaluateAdmittedStepAttempt(Guid.Empty, step, process, sta,
                0x0100, 0x5a, admittedImage, false, false, false, 0);
            Guid currentAttempt = Guid.NewGuid();
            var currentAttemptResult = frontend.EvaluateAdmittedStepAttempt(currentAttempt, step, process, sta,
                0x0100, 0x5a, admittedImage, false, false, false, 0);
            var (comparisonAttempt, comparison) = frontend.EvaluateAdmittedStepAndCompare(currentAttempt,
                step, process, sta, 0x0100, 0x5a, admittedImage, false, false, false, 0);
            if (emptyAttemptResult.AttemptId != Guid.Empty || emptyAttemptResult.RefusalCode != "FG04-ADMISSION-ATTEMPT" ||
                emptyAttemptResult.Retirement is not null || emptyAttemptResult.Artifacts is not null ||
                emptyAttemptResult.InputProgramCounter is not null || emptyAttemptResult.InputAccumulator is not null ||
                currentAttemptResult.AttemptId != currentAttempt || currentAttemptResult.RefusalCode is not null ||
                currentAttemptResult.RefusalReason is not null || currentAttemptResult.Retirement is null ||
                currentAttemptResult.Artifacts is null ||
                currentAttemptResult.BoundaryCheckpointSha256 != currentAttemptResult.Artifacts.MemoryBoundaryCheckpointSha256 ||
                currentAttemptResult.SourceSha256 != currentAttemptResult.Artifacts.SourceSha256 ||
                currentAttemptResult.ImageSha256 != currentAttemptResult.Artifacts.InputImageSha256 ||
                currentAttemptResult.InputProgramCounter != 0x0100 || currentAttemptResult.InputAccumulator != 0x5a ||
                comparisonAttempt.AttemptId != currentAttempt || comparisonAttempt.RefusalCode is not null ||
                comparisonAttempt.Retirement is null || comparisonAttempt.Artifacts is null ||
                comparison is null || comparison.AttemptId != currentAttempt)
                throw new InvalidOperationException("Empty-attempt refusal or accepted same-attempt artifact pins are inconsistent.");
            Console.WriteLine("FG03 snapshot capability, empty-attempt refusal, and local same-attempt artifact bridge PASS " +
                "(snapshot provider unavailable; bridge output is not an independent CPU oracle).");
            return Task.CompletedTask;
        }

        if (stopAfterAdmissionPinNulls)
        {
            byte[] pinImage = new byte[65_536];
            pinImage[0x0100] = 0x32; pinImage[0x0101] = 0x10; pinImage[0x0102] = 0x20;
            var attempt = frontend.EvaluateAdmittedStepAttempt(Guid.NewGuid(), step, process, sta,
                0x0100, 0x5a, pinImage, false, false, false, 0);
            if (attempt.RefusalCode is not null || attempt.Retirement is null || attempt.Artifacts is null)
                throw new InvalidOperationException("Pin-null vector could not obtain the local same-attempt artifact tuple: " + attempt.RefusalCode);
            byte[] checkpoint = attempt.Artifacts.MemoryBoundaryCheckpointBytes.ToArray();
            byte[] sourceBytes = attempt.Artifacts.SourceBytes.ToArray();
            byte[] effectMapBytes = attempt.Artifacts.EffectMapBytes.ToArray();
            BehavioralFunctionBoundary boundary = MemoryBoundaryCheckpointCodec.Decode(checkpoint);
            StepMemoryBirProjection projection = attempt.Retirement.MemoryEffects;
            var validShapePins = new StepMemorySemanticReaderPins(
                Sha(checkpoint), Sha(pinImage), Sha(effectMapBytes), Sha(sourceBytes),
                PinnedRoslynCandidateInputs.DecodeUtf8Source(sourceBytes), effectMapBytes,
                65_536, sourceBytes, Sha(checkpoint));
            var cases = new (string Name, StepMemorySemanticReaderPins Pins)[]
            {
                ("BoundarySha256", validShapePins with { BoundarySha256 = null! }),
                ("CanonicalBirSha256", validShapePins with { CanonicalBirSha256 = null }),
                ("ImageSha256", validShapePins with { ImageSha256 = null! }),
                ("SourceSha256", validShapePins with { SourceSha256 = null! }),
                ("EffectMapSha256", validShapePins with { EffectMapSha256 = null! }),
                ("SourceText", validShapePins with { SourceText = null! })
            };
            foreach (var item in cases)
            {
                SemanticBirAdmissionResult refused = frontend.AdmitSemanticBir(process, sta,
                    0x0100, 0x5a, pinImage, checkpoint, sourceBytes, effectMapBytes,
                    boundary, projection, item.Pins);
                if (refused.Accepted || refused.RefusalCode != "FG04-ADMISSION-PIN" ||
                    refused.ReaderSuccess is not null || refused.Projection is not null)
                    throw new InvalidOperationException($"Null {item.Name} did not fail closed at the admission-pin gate: " +
                        refused.RefusalCode + " " + refused.RefusalReason);
            }
            Console.WriteLine("FG04 all six null admission digest/text pins returned FG04-ADMISSION-PIN with no reader result or projection.");
            return Task.CompletedTask;
        }
        if (stopAfterOracleBridge)
        {
            byte[] oracleImage = new byte[65_536];
            oracleImage[0x0100] = 0x32; oracleImage[0x0101] = 0x10; oracleImage[0x0102] = 0x20;
            var attempt = frontend.EvaluateAdmittedStepAttempt(Guid.NewGuid(), step, process, sta,
                0x0100, 0x5a, oracleImage, false, false, false, 0);
            if (attempt.RefusalCode is not null || attempt.Retirement is null || attempt.Artifacts is null ||
                attempt.InputProgramCounter is null || attempt.InputAccumulator is null)
                throw new InvalidOperationException("Oracle bridge vector could not obtain the local attempt tuple: " + attempt.RefusalCode);
            AdmittedStepArtifactBundle artifacts = attempt.Artifacts;
            CircuitWeave.Verification.IndependentLadder.PinnedStaOracleResult expected = CircuitWeave.Verification.IndependentLadder.PinnedStaOracle.Evaluate(attempt.AttemptId,
                artifacts.MemoryBoundaryCheckpointBytes.ToArray(), artifacts.MemoryBoundaryCheckpointSha256,
                artifacts.InputImageBytes.ToArray(), artifacts.InputImageSha256,
                attempt.InputProgramCounter.Value, attempt.InputAccumulator.Value,
                artifacts.SourceBytes.ToArray(), artifacts.SourceSha256,
                artifacts.EffectMapBytes.ToArray(), artifacts.EffectMapSha256);
            AdmittedStepOracleBridgeResult matched = AdmittedStepOracleBridge.Compare(expected, attempt);
            if (!matched.Matched || matched.AttemptId != attempt.AttemptId || matched.RefusalCode is not null)
                throw new InvalidOperationException("The supplied local oracle expectation did not match the same-attempt result: " + matched.RefusalCode);

            var missingSourcePin = AdmittedStepOracleBridge.Compare(expected with { SourceSha256 = null }, attempt);
            var missingEffectMapPin = AdmittedStepOracleBridge.Compare(expected with { EffectMapSha256 = null }, attempt);
            var wrongAttempt = AdmittedStepOracleBridge.Compare(expected with { AttemptId = Guid.NewGuid() }, attempt);
            var invalidArtifact = attempt with
            {
                Artifacts = artifacts with { EffectMapSha256 = new string('0', 64) }
            };
            var invalidArtifactResult = AdmittedStepOracleBridge.Compare(expected, invalidArtifact);
            var changedRetirement = attempt with
            {
                Retirement = attempt.Retirement with { Cycles = attempt.Retirement.Cycles - 1 }
            };
            var changedResult = AdmittedStepOracleBridge.Compare(expected, changedRetirement);
            if (missingSourcePin.RefusalCode != "FG-STA-INPUT" || missingEffectMapPin.RefusalCode != "FG-STA-INPUT" ||
                wrongAttempt.RefusalCode != "FG-STA-ATTEMPT" || invalidArtifactResult.RefusalCode != "FG-STA-INPUT" ||
                changedResult.RefusalCode != "HWV1021")
                throw new InvalidOperationException("The supplied-expectation bridge did not preserve the queued typed refusal cases.");
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            bool cancellationObserved = false;
            try { _ = AdmittedStepOracleBridge.Compare(expected, attempt, cancelled.Token); }
            catch (OperationCanceledException) { cancellationObserved = true; }
            if (!cancellationObserved)
                throw new InvalidOperationException("The supplied-expectation bridge did not propagate pre-cancellation.");
            Console.WriteLine("FG03 supplied-expectation bridge match and missing-pin/attempt/artifact/retirement/cancellation checks PASS (local oracle implementation; no independent approval).");
            return Task.CompletedTask;
        }
        if (stopAfterPreparedStage)
        {
            byte[] preparedImage = new byte[65_536];
            preparedImage[0x0100] = 0x32; preparedImage[0x0101] = 0x10; preparedImage[0x0102] = 0x20;
            var sourceCandidateResult = frontend.PrepareStepSourceCandidate(step, process, sta, default);
            var sourceCandidate = sourceCandidateResult.Candidate;
            static string ExactSymbol(HardwareBindingSource source) =>
                $"M:{source.Type}.{source.Member}({string.Join(',', source.ParameterTypes)})";
            if (sourceCandidate is null || sourceCandidateResult.Refusal is not null ||
                !sourceCandidate.CandidateOnly || sourceCandidate.StepSymbol != ExactSymbol(step) ||
                sourceCandidate.ProcessSymbol != ExactSymbol(process) || sourceCandidate.StaSymbol != ExactSymbol(sta) ||
                sourceCandidate.CallPath != "Cpu.cs" || sourceCandidate.CallStart < 0 || sourceCandidate.CallLength <= 0 ||
                sourceCandidate.MemoryId.Length == 0 || !sourceCandidate.BackingSymbol.EndsWith("_bytes", StringComparison.Ordinal))
                throw new InvalidOperationException("Prepared source candidate did not preserve the exact source symbols and backing identity: " +
                    sourceCandidateResult.Refusal);
            StepMemoryBirProjection preparedProjection = frontend.InspectStepMemoryBir(step, process, sta,
                0x0100, preparedImage);
            var sourceFiles = all.SourceFilePins();
            var effectPaths = preparedProjection.Effects.Select(effect => effect.SourcePath)
                .ToHashSet(StringComparer.Ordinal);
            var effectSourceFiles = sourceFiles.Where(file => effectPaths.Contains(file.Path)).ToArray();
            if (effectSourceFiles.Length is < 1 or > 4 ||
                !StepMemorySourceSyntaxPins.Matches(effectSourceFiles, preparedProjection.Effects, default))
                throw new InvalidOperationException("Pinned source files for the four prepared effects did not match their unique syntax nodes.");
            Guid preparedAttempt = Guid.NewGuid();
            SemanticBirAdmissionResult admission = BoundedRoslynHardwareFrontend.AdmittedStepStage.IssuePrepared(
                frontend, preparedAttempt, step, process, sta, 0x0100, 0x5a, preparedImage,
                out var stage, default);
            if (!admission.Accepted)
            {
                if (admission.RefusalCode != "FG04-MAPPING-SOURCE" || sourceFiles.Length <= 4 ||
                    stage is not null || admission.ReaderSuccess is not null || admission.Projection is not null)
                    throw new InvalidOperationException("Prepared identity-bound semantic stage did not preserve the stable fail-closed address-mapping refusal with no published stage: " +
                        admission.RefusalCode + " " + admission.RefusalReason);
                Console.WriteLine($"FG04 source candidate PASS; semantic reader address-mapping refusal PASS (all source pins={sourceFiles.Length}; effect source pins={effectSourceFiles.Length}; unique syntax helper passes; no stage published).");
                return Task.CompletedTask;
            }
            if (stage is null || stage.AttemptId != preparedAttempt ||
                admission.ReaderSuccess is null || admission.Projection is null ||
                admission.ReaderSuccess.CanonicalBirSha256 != stage.CanonicalBirSha256 ||
                admission.ReaderSuccess.FrozenImageSha256 != Sha(preparedImage) ||
                admission.ReaderSuccess.NextPc != 0x0103 || admission.ReaderSuccess.Cycles != 13 ||
                admission.ReaderSuccess.Effects.Select(effect => effect.Kind).SequenceEqual(
                    ["fetch", "read-low", "read-high", "write-accumulator"]) == false ||
                admission.ReaderSuccess.Effects[3].InputVersion != "mem_v0" ||
                admission.ReaderSuccess.Effects[3].OutputVersion != "mem_v1" ||
                stage.Retirement.NextPc != 0x0103 || stage.Retirement.Cycles != 13 ||
                !stage.Retirement.Reads.SequenceEqual([((ushort)0x0100, (byte)0x32),
                    ((ushort)0x0101, (byte)0x10), ((ushort)0x0102, (byte)0x20)]) ||
                stage.Retirement.Write != ((ushort)0x2010, (byte)0x5a) ||
                stage.Retirement.NextMemory[0x2010] != 0x5a || preparedImage[0x2010] != 0)
                throw new InvalidOperationException("Prepared identity-bound semantic stage did not preserve the expected local STA result: " +
                    admission.RefusalCode + " " + admission.RefusalReason);
            Console.WriteLine($"FG04 prepared identity-bound stage PASS (local sample; canonicalSha={stage.CanonicalBirSha256}; effects={admission.Projection.Effects.Length}; no Host custody).");
            return Task.CompletedTask;
        }

        if (stopAfterSchedulerDiagnostic)
        {
            byte[] scheduleImage = new byte[65_536];
            scheduleImage[0x0100] = 0x32; scheduleImage[0x0101] = 0x10; scheduleImage[0x0102] = 0x20;
            bool typedRefusal = false;
            bool candidateReturned = false;
            string? observed = null;
            try
            {
                _ = frontend.EvaluateAdmittedStepSchedule(Guid.NewGuid(), step, process, sta,
                    0x0100, 0x5a, scheduleImage, false, false, false, 0,
                    new ScheduleMemoryPortConstraint("memory", 1, 1, 1, 0, true), 3, 0,
                    "8080-step", 1000, 50, new("sta.form-address", 1, 50, true, "address", 1),
                    new("step.next-pc", 1, 50, true, "pc", 1), [new("address", 1, 1)]);
                candidateReturned = true;
            }
            catch (InvalidDataException error)
            {
                observed = error.Message;
                typedRefusal = error.Message == "Operation 'step.next-pc' names an unknown resource.";
            }
            if (!typedRefusal || candidateReturned)
                throw new InvalidOperationException("Scheduler did not preserve the exact fail-closed missing-resource outcome with no candidate: " + observed);
            Console.WriteLine("FG05 scheduler refused the unmapped step.next-pc resource; no candidate was returned.");
            return Task.CompletedTask;
        }

        byte[] image = new byte[65_536];
        image[0x0100] = 0x32; image[0x0101] = 0x10; image[0x0102] = 0x20;
        var canonicalTrees = sourceRows.Select(row => CSharpSyntaxTree.ParseText(
            PinnedRoslynCandidateInputs.DecodeUtf8Source(row.bytes), path: row.name)).ToArray();
        var canonicalMetadata = references.Select(row => MetadataReference.CreateFromImage(row.bytes)).ToArray();
        var canonicalCompilation = CSharpCompilation.Create("emu8080.Core", canonicalTrees, canonicalMetadata,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var canonicalResolver = new RoslynHardwareSymbolResolver();
        var canonicalBoundary = BoundedRoslynHardwareFrontend.BuildPinnedProcessOp(canonicalCompilation,
            canonicalResolver.ResolveExactMethod(canonicalCompilation, process),
            canonicalResolver.ResolveExactMethod(canonicalCompilation, sta),
            sourceRows.ToDictionary(row => row.name, row => row.Item3, StringComparer.Ordinal), image, default);
        byte[] canonicalBirBytes = MemoryBoundaryCheckpointCodec.Encode(canonicalBoundary);
        string canonicalBirSha = Sha(canonicalBirBytes);
        Require(frontend.TryProduceProcessOpReaderResult(process, sta, 0x0100, 0x5a, image,
            canonicalBirBytes, canonicalBirSha,
            out var readerSuccess, out var readerRefusal) && readerSuccess is not null && readerRefusal is null &&
            readerSuccess.CanonicalBirSha256 == canonicalBirSha &&
            readerSuccess.BoundaryIdentity != readerSuccess.CanonicalBirSha256 &&
            readerSuccess.NextPc == 0x0103 && readerSuccess.Cycles == 13 &&
            readerSuccess.Effects.Select(effect => effect.Kind).SequenceEqual(
                ["fetch", "read-low", "read-high", "write-accumulator"]) &&
            readerSuccess.Effects[3].InputVersion == "mem_v0" && readerSuccess.Effects[3].OutputVersion == "mem_v1",
            "typed ProcessOp reader producer did not emit the expected four effects");
        Require(!frontend.TryProduceProcessOpReaderResult(process, sta, 0x0100, 0x5a, image,
                out var legacySuccess, out var legacyRefusal) && legacySuccess is null && legacyRefusal is not null,
            "legacy ProcessOp reader overload accepted absent canonical BIR bytes");
        Require(!frontend.TryProduceProcessOpReaderResult(process, sta, 0x0100, 0x5a, image,
                ReadOnlyMemory<byte>.Empty, out var emptySuccess, out var emptyRefusal) &&
            emptySuccess is null && emptyRefusal is not null,
            "typed ProcessOp reader accepted empty canonical BIR bytes");
        Require(!frontend.TryProduceProcessOpReaderResult(process, sta, 0x0100, 0x5a, image,
                canonicalBirBytes, new string('0', 64), out var mismatchedSuccess, out var mismatchedRefusal) &&
            mismatchedSuccess is null && mismatchedRefusal is not null,
            "typed ProcessOp reader accepted an independently pinned canonical SHA mismatch");
        byte[] changedCanonicalBirBytes = [.. canonicalBirBytes, 0x00];
        Require(!frontend.TryProduceProcessOpReaderResult(process, sta, 0x0100, 0x5a, image,
                changedCanonicalBirBytes, canonicalBirSha, out var changedBytesSuccess, out var changedBytesRefusal) &&
            changedBytesSuccess is null && changedBytesRefusal is not null,
            "typed ProcessOp reader accepted changed canonical bytes under a stale digest");
        var changedReaderImage = image.ToArray(); changedReaderImage[0x0100] = 0;
        Require(!frontend.TryProduceProcessOpReaderResult(process, sta, 0x0100, 0x5a, changedReaderImage,
            canonicalBirBytes, canonicalBirSha,
            out var refusedSuccess, out var refusedReader) && refusedSuccess is null && refusedReader is not null,
            "typed ProcessOp reader accepted changed opcode");
        if (stopAfterProcessOp)
        {
            Console.WriteLine($"FG-02 ProcessOp canonical SHA contract checks PASS (local checkpoint; bytes={canonicalBirBytes.Length}; sha256={canonicalBirSha}; approval not established).");
            return Task.CompletedTask;
        }
        Require(Sha(image) == "a9c979ded871cd df30d17dc39a0408638b32ca52a0782945d46521f80fc079f3".Replace(" ", ""),
            "independent v0 image digest differs");
        Require(frontend.TryEvaluateStep(step, process, sta, 0x0100, 0x5a, image,
            false, false, false, 0, out var retirement, out var refusal), "TryEvaluateStep refused: " + refusal);
        StepRetirement current = retirement ?? throw new InvalidOperationException("successful Step returned no retirement");
        Require(current.NextPc == 0x0103 && current.Cycles == 13 &&
            current.Reads.SequenceEqual([((ushort)0x0100, (byte)0x32), ((ushort)0x0101, (byte)0x10), ((ushort)0x0102, (byte)0x20)]) &&
            current.Write == ((ushort)0x2010, (byte)0x5a) && current.NextMemory[0x2010] == 0x5a &&
            current.MemoryEffects.Effects.Select(e => e.OperationId).SequenceEqual(
                ["step.fetch-opcode", "sta.read-low", "sta.read-high", "sta.write-accumulator"]),
            "STA retirement/effect order differs from independent vector");
        Require(Sha(current.NextMemory.AsSpan()) == "abcd26ef4937ec5eb5ae0196ba42412e55e2be844a5c90e91c3b1d4d7ef28636",
            "independent v1 image digest differs");

        byte[] wrap = new byte[65_536]; wrap[0xfffe] = 0x32; wrap[0xffff] = 0x10; wrap[0] = 0x20;
        Require(frontend.TryEvaluateStep(step, process, sta, 0xfffe, 0x5a, wrap,
            false, false, false, 0, out var wrapped, out refusal), "ushort wrap Step refused: " + refusal);
        StepRetirement wrapResult = wrapped ?? throw new InvalidOperationException("wrapped Step returned no retirement");
        Require(wrapResult.NextPc == 1 && wrapResult.Reads.SequenceEqual(
            [((ushort)0xfffe, (byte)0x32), ((ushort)0xffff, (byte)0x10), ((ushort)0, (byte)0x20)]) &&
            wrapResult.Write == ((ushort)0x2010, (byte)0x5a), "ushort wrap order/result differs");

        byte[] selfOverwrite = new byte[65_536];
        selfOverwrite[0xffff] = 0x32;
        byte[] selfOverwriteBefore = selfOverwrite.ToArray();
        Require(frontend.TryEvaluateStep(step, process, sta, 0xffff, 0x5a, selfOverwrite,
            false, false, false, 0, out var selfOverwriteRetirement, out refusal),
            "self-overwrite Step refused: " + refusal);
        StepRetirement selfOverwriteResult = selfOverwriteRetirement
            ?? throw new InvalidOperationException("self-overwrite Step returned no retirement");
        Require(selfOverwriteResult.Reads.SequenceEqual([
                ((ushort)0xffff, (byte)0x32), ((ushort)0, (byte)0), ((ushort)1, (byte)0)]) &&
            selfOverwriteResult.Write == ((ushort)0, (byte)0x5a) &&
            selfOverwriteResult.NextPc == 2 && selfOverwriteResult.Cycles == 13 &&
            selfOverwriteResult.NextMemory[0] == 0x5a &&
            Enumerable.Range(0, 65_536).Count(index =>
                selfOverwriteResult.NextMemory[index] != selfOverwriteBefore[index]) == 1 &&
            selfOverwrite.AsSpan().SequenceEqual(selfOverwriteBefore) &&
            Sha(selfOverwriteBefore) == "50789d4146908c029502aa3dd8b61d76d325d2791ebc8d27c577def9c9b9c07a" &&
            Sha(selfOverwriteResult.NextMemory.AsSpan()) == "8f81a4dbaf148973a41d5ed846bf55cbf01f6f6672680539a29719d8cc933501",
            "self-overwrite must read wrapped operands, commit only address zero and preserve caller image");
        using (var preCancelled = new CancellationTokenSource())
        {
            preCancelled.Cancel();
            StepRetirement? cancelledRetirement = null;
            string? cancelledRefusal = null;
            bool cancellationObserved = false;
            try
            {
                _ = frontend.TryEvaluateStep(step, process, sta, 0xffff, 0x5a, selfOverwrite,
                    false, false, false, 0, out cancelledRetirement, out cancelledRefusal,
                    preCancelled.Token);
            }
            catch (OperationCanceledException) { cancellationObserved = true; }
            Require(cancellationObserved && cancelledRetirement is null &&
                selfOverwrite.AsSpan().SequenceEqual(selfOverwriteBefore),
                "pre-cancelled Step must publish no retirement and preserve caller image");
        }
        if (stopAfterWrapSelfOverwrite)
        {
            Console.WriteLine("FG-03 wrapped self-overwrite and pre-cancel PASS (local sample; mid-operation cancellation seam unavailable; independent CPU oracle not supplied).");
            return Task.CompletedTask;
        }

        byte[] otherOpcode = image.ToArray(); otherOpcode[0x0100] = 0x00;
        Require(!frontend.TryEvaluateStep(step, process, sta, 0x0100, 0x5a, otherOpcode,
                false, false, false, 0, out var refusedRetirement, out refusal) &&
            refusedRetirement is null && refusal is not null,
            "non-STA opcode unexpectedly produced a retirement");

        var mutableRegisters = sourceRows.Select(row => row.name == "Cpu.cs"
            ? (row.name, bytes: System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(row.bytes)
                .Replace("public Registers Registers { get; }", "public Registers Registers { get; private set; }", StringComparison.Ordinal)), row.Item3)
            : row).ToArray();
        var changedCpu = mutableRegisters.Single(row => row.name == "Cpu.cs").bytes;
        mutableRegisters = mutableRegisters.Select(row => row.name == "Cpu.cs" ?
            (row.name, row.bytes, Sha(changedCpu)) : row).ToArray();
        var mutatedInputs = new PinnedRoslynCandidateInputs("Cpu.cs", "emu8080.Core", mutableRegisters, references,
            configuration: "ExplicitFilesOnly", languageVersion: "15.0", outputType: "Library");
        var mutatedFrontend = new BoundedRoslynHardwareFrontend(mutatedInputs);
        var mutatedStep = mutatedInputs.DescribeSource("urn:circuitweave:actual8080-local-test", commit,
            "emu8080.Core.Cpu", "Step", ["emu8080.Core.Memory"], "System.Int32");
        var mutatedProcess = mutatedInputs.DescribeSource("urn:circuitweave:actual8080-local-test", commit,
            "emu8080.Core.Cpu", "ProcessOp", ["emu8080.Core.Memory", "System.UInt16"], "System.Int32");
        var mutatedSta = mutatedInputs.DescribeSource("urn:circuitweave:actual8080-local-test", commit,
            "emu8080.Core.Ops", "STA", ["emu8080.Core.Memory", "emu8080.Core.Cpu"], "System.Int32");
        Require(!mutatedFrontend.TryEvaluateStep(mutatedStep, mutatedProcess, mutatedSta, 0x0100, 0x5a, image,
                false, false, false, 0, out var identityRetirement, out var identityRefusal) &&
            identityRetirement is null && identityRefusal?.Contains("CWID024", StringComparison.Ordinal) == true,
            "mutable Registers storage did not trigger CWID024 refusal");
        string cpuText = PinnedRoslynCandidateInputs.DecodeUtf8Source(
            sourceRows.Single(row => row.name == "Cpu.cs").bytes);
        byte[] changedCpuReceiver = System.Text.Encoding.UTF8.GetBytes(cpuText.Replace(
            "Ops.STA(memory, this)", "Ops.STA(memory, new Cpu(Registers, Bus))", StringComparison.Ordinal));
        var receiverRows = sourceRows.Select(row => row.name == "Cpu.cs"
            ? (row.name, changedCpuReceiver, Sha(changedCpuReceiver)) : row).ToArray();
        var receiverInputs = new PinnedRoslynCandidateInputs("Cpu.cs", "emu8080.Core", receiverRows, references,
            configuration: "ExplicitFilesOnly", languageVersion: "15.0", outputType: "Library");
        var receiverFrontend = new BoundedRoslynHardwareFrontend(receiverInputs);
        var receiverStep = receiverInputs.DescribeSource("urn:circuitweave:actual8080-local-test", commit,
            "emu8080.Core.Cpu", "Step", ["emu8080.Core.Memory"], "System.Int32");
        var receiverProcess = receiverInputs.DescribeSource("urn:circuitweave:actual8080-local-test", commit,
            "emu8080.Core.Cpu", "ProcessOp", ["emu8080.Core.Memory", "System.UInt16"], "System.Int32");
        var receiverSta = receiverInputs.DescribeSource("urn:circuitweave:actual8080-local-test", commit,
            "emu8080.Core.Ops", "STA", ["emu8080.Core.Memory", "emu8080.Core.Cpu"], "System.Int32");
        Require(!receiverFrontend.TryEvaluateStep(receiverStep, receiverProcess, receiverSta, 0x0100, 0x5a, image,
                false, false, false, 0, out var processReceiverRetirement, out var processReceiverRefusal) &&
            processReceiverRetirement is null && processReceiverRefusal is not null,
            "altered STA Cpu receiver unexpectedly produced a retirement");

        var intent = new ScheduleBirIntent("M:" + step.Type + "." + step.Member + "(" +
            string.Join(',', step.ParameterTypes) + ")", new string('a', 64), new string('b', 64), new string('c', 64));
        var memory = new ScheduleMemoryPortConstraint("memory", 1, 1, 1, 0, true);
        var serial = StepStaScheduleV1.CreateSerial(intent, memory, 3, 0, "8080-step", 1000, 100,
            new("sta.form-address", 1, 100, true, "address", 1),
            new("step.next-pc", 1, 100, true, "pc", 1),
            [new("address", 1, 1), new("pc", 1, 1)]);
        Require(serial.Calendar.Where(e => e.ResourceId == "memory").Select(e => e.IssueCycle)
            .SequenceEqual([0, 3, 6, 9]) && serial.RetirementCycle == 11,
            "CreateSerial calendar or retirement differs");
        Require(serial.CheckMemoryCalendar(intent, memory, 3, 0, 2).Feasible,
            "serial schedule rejected the conditional HB transfer timing profile");
        foreach (var variant in new[] { ("dedicated", Cpu8080P0FunctionalUnitCatalog.Dedicated),
                     ("shared", Cpu8080P0FunctionalUnitCatalog.Shared) })
        {
            var targetRows = variant.Item2.Units.ToImmutableDictionary(unit => unit.ResourceId,
                _ => new Cpu8080P0ResourceTiming(1, 50, 1, 1, 1), StringComparer.Ordinal);
            var staInput = frontend.InspectStaScheduleInput(sta, image, variant.Item1, targetRows);
            Require(staInput.Resources.Accepted && staInput.Resources.TimingBindings.Any(binding =>
                    binding.Signature == "Add:ushort(ushort,ushort)" && binding.RequiredResourceId is not null),
                $"{variant.Item1} catalog did not bind the STA PC update");
            Require(staInput.AddressMapping == new Cpu8080P0AddressMapping(
                    "read_lo", "read_hi", "lo_i32", "hi_i32", "hi_shift", "word_i32", "word_u16"),
                $"{variant.Item1} address mapping does not match expected SSA identities: {staInput.AddressMapping}");
            Require(staInput.Effects.Select(effect => effect.OperationId).SequenceEqual(
                    ["sta.read-low", "sta.read-high", "sta.write-accumulator"]) &&
                staInput.Effects.Select(effect => effect.InputVersion).Distinct(StringComparer.Ordinal).Count() == 1 &&
                staInput.Effects.All(effect => effect.InputVersion == "mem_v0") &&
                staInput.Effects.Single(effect => effect.OperationId == "sta.write-accumulator").OutputVersion == "mem_v1",
                $"{variant.Item1} address mapping does not preserve ordered memory versions");
        }
        string utilsText = PinnedRoslynCandidateInputs.DecodeUtf8Source(
            sourceRows.Single(row => row.name == "Utils.cs").bytes);
        byte[] alteredUtils = System.Text.Encoding.UTF8.GetBytes(utilsText.Replace("hi << 8", "hi << 7", StringComparison.Ordinal));
        var alteredRows = sourceRows.Select(row => row.name == "Utils.cs"
            ? (row.name, alteredUtils, Sha(alteredUtils)) : row).ToArray();
        var alteredInputs = new PinnedRoslynCandidateInputs("Cpu.cs", "emu8080.Core", alteredRows, references,
            configuration: "ExplicitFilesOnly", languageVersion: "15.0", outputType: "Library");
        var alteredSta = alteredInputs.DescribeSource("urn:circuitweave:actual8080-local-test", commit,
            "emu8080.Core.Ops", "STA", ["emu8080.Core.Memory", "emu8080.Core.Cpu"], "System.Int32");
        bool mappingRefused = false;
        try
        {
            _ = new BoundedRoslynHardwareFrontend(alteredInputs).InspectStaScheduleInput(
                alteredSta, image, "dedicated", Cpu8080P0FunctionalUnitCatalog.Dedicated.Units
                    .ToImmutableDictionary(unit => unit.ResourceId,
                        _ => new Cpu8080P0ResourceTiming(1, 50, 1, 1, 1), StringComparer.Ordinal));
        }
        catch (InvalidDataException) { mappingRefused = true; }
        Require(mappingRefused, "altered STA shift constant was accepted by address mapping");

        var target = Cpu8080P0FunctionalUnitCatalog.Dedicated.Units.ToImmutableDictionary(unit => unit.ResourceId,
            _ => new Cpu8080P0ResourceTiming(1, 50, 1, 1, 1), StringComparer.Ordinal);
        var inspected = frontend.InspectStaScheduleInput(sta, image, "dedicated", target);
        var memoryProfile = new ScheduleMemoryPortConstraint("memory", 1, 1, 1, 0, true);
        ScheduleOperationProfile addressProfile = new("sta.form-address", 1, 50, true, "address", 1);
        ScheduleOperationProfile pcProfile = inspected.GetSerialNextPcProfile();
        ImmutableArray<ScheduleResourceCapacity> units = [.. inspected.Resources.Resources.Select(resource =>
            new ScheduleResourceCapacity(resource.Id, resource.Capacity, resource.IssueIntervalCycles)),
            new("address", 1, 1)];
        ScheduledStepCandidate ScheduleStage(Guid id, ushort pc, byte accumulator, byte[] snapshot)
        {
            SemanticBirAdmissionResult admission = frontend.AdmitStepStage(id, step, process, sta,
                pc, accumulator, snapshot, out BoundedRoslynHardwareFrontend.AdmittedStepStage? stage);
            Require(admission.Accepted && stage is not null,
                "prepared stage refused before serial scheduling: " + admission.RefusalCode + " " + admission.RefusalReason);
            return frontend.EvaluateStepScheduleCandidate(stage!, id, pc, accumulator, Sha(snapshot),
                memoryProfile, 3, 0, "8080-step", 1000, 50, addressProfile, pcProfile, units, default);
        }

        if (stopAfterScheduleGuardMutations)
        {
            byte[] validImage = image.ToArray();
            var admission = frontend.AdmitStepStage(Guid.NewGuid(), step, process, sta, 0x0100, 0x5a,
                validImage, out BoundedRoslynHardwareFrontend.AdmittedStepStage? validStage);
            Require(admission.Accepted && validStage is not null, "valid prepared stage was refused");
            Guid attempt = validStage!.AttemptId;
            string imageSha = Sha(validImage);
            void SetStage(string name, object value) => typeof(BoundedRoslynHardwareFrontend.AdmittedStepStage)
                .GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(validStage, value);
            void ExpectRefusal(string label, Action mutate)
            {
                SetStage("<Retirement>k__BackingField", validStage.Retirement);
                SetStage("<Projection>k__BackingField", validStage.Projection);
                mutate();
                bool refused = false;
                try
                {
                    _ = frontend.EvaluateStepScheduleCandidate(validStage, attempt, 0x0100, 0x5a, imageSha,
                        memoryProfile, 3, 0, "8080-step", 1000, 50, addressProfile, pcProfile, units, default);
                }
                catch (InvalidDataException) { refused = true; }
                Require(refused, label + " mutation was accepted");
            }
            ExpectRefusal("wrong first read address", () =>
            {
                var reads = validStage.Retirement.Reads.ToArray(); reads[0] = ((ushort)0x0101, reads[0].Value);
                SetStage("<Retirement>k__BackingField", validStage.Retirement with { Reads = reads.ToImmutableArray() });
            });
            ExpectRefusal("wrong second read address", () =>
            {
                var reads = validStage.Retirement.Reads.ToArray(); reads[1] = ((ushort)0x0103, reads[1].Value);
                SetStage("<Retirement>k__BackingField", validStage.Retirement with { Reads = reads.ToImmutableArray() });
            });
            ExpectRefusal("wrong third read address", () =>
            {
                var reads = validStage.Retirement.Reads.ToArray(); reads[2] = ((ushort)0x0104, reads[2].Value);
                SetStage("<Retirement>k__BackingField", validStage.Retirement with { Reads = reads.ToImmutableArray() });
            });
            ExpectRefusal("wrong opcode", () =>
            {
                var reads = validStage.Retirement.Reads.ToArray(); reads[0] = (reads[0].Address, (byte)0x00);
                SetStage("<Retirement>k__BackingField", validStage.Retirement with { Reads = reads.ToImmutableArray() });
            });
            ExpectRefusal("wrong accumulator write", () =>
                SetStage("<Retirement>k__BackingField", validStage.Retirement with { Write = ((ushort)0x0000, (byte)0x00) }));
            ExpectRefusal("wrong effect order", () =>
            {
                var effects = validStage.Projection.Effects.ToArray(); (effects[0], effects[1]) = (effects[1], effects[0]);
                SetStage("<Projection>k__BackingField", validStage.Projection with { Effects = effects.ToImmutableArray() });
            });
            Console.WriteLine("FG05 scheduler guard mutation matrix PASS: valid stage plus six refusals; no schedule candidate asserted.");
            return Task.CompletedTask;
        }

        Guid attemptId = Guid.NewGuid();
        ScheduledStepCandidate integrated;
        try
        {
            integrated = ScheduleStage(attemptId, 0x0100, 0x5a, image);
        }
        catch (InvalidDataException exception) when
            (exception.Message == "Operation 'step.next-pc' names an unknown resource.")
        {
            Console.WriteLine("FG05/06 SEM1/SEM2 pre-schedule checks PASS; prepared stage accepted; " +
                "scheduler refused unmapped step.next-pc and returned no candidate. Candidate/certificate " +
                "mutation checks are NotRun pending caller resource ID/capacity rows.");
            return Task.CompletedTask;
        }
        Require(integrated.AttemptId == attemptId && integrated.Retirement.NextPc == 0x0103 &&
            integrated.Retirement.Cycles == 13 && integrated.Retirement.MemoryEffects.Effects.SequenceEqual(
                current.MemoryEffects.Effects) && integrated.Retirement.Reads.SequenceEqual(current.Reads) &&
            integrated.Retirement.Write == current.Write &&
            integrated.Schedule.Calendar.Where(entry => entry.ResourceId == "memory")
                .Select(entry => entry.IssueCycle).SequenceEqual([0, 3, 6, 9]) &&
            integrated.Schedule.RetirementCycle == 11,
            "shared-boundary Step candidate differs from the direct candidate or serial schedule");
        var wrongIntent = new ScheduleBirIntent("M:Changed.Step()", new string('a', 64),
            new string('b', 64), new string('c', 64));
        Require(!integrated.Schedule.CheckMemoryCalendar(wrongIntent, memoryProfile, 3, 0, 2).Feasible,
            "certificate accepted an independent intent for another Step symbol");
        var retry = ScheduleStage(Guid.NewGuid(), 0x0100, 0x5a, image);
        Require(retry.AttemptId != integrated.AttemptId &&
            retry.Schedule.Certificate.ProblemDigest != integrated.Schedule.Certificate.ProblemDigest,
            "a changed attempt ID reused the previous schedule certificate");
        var changedAccumulator = ScheduleStage(Guid.NewGuid(), 0x0100, 0x5b, image);
        byte[] changedImage = image.ToArray(); changedImage[0x3000] = 0x7f;
        var changedSnapshot = ScheduleStage(Guid.NewGuid(), 0x0100, 0x5a, changedImage);
        byte[] movedPcImage = new byte[65_536]; movedPcImage[0x0200] = 0x32;
        movedPcImage[0x0201] = 0x10; movedPcImage[0x0202] = 0x20;
        var changedPc = ScheduleStage(Guid.NewGuid(), 0x0200, 0x5a, movedPcImage);
        Require(new[] { changedAccumulator.Schedule.Certificate.ProblemDigest,
                changedSnapshot.Schedule.Certificate.ProblemDigest, changedPc.Schedule.Certificate.ProblemDigest }
                .All(digest => digest != integrated.Schedule.Certificate.ProblemDigest),
            "changed A, frozen image or PC reused the original schedule digest");
        Require(!integrated.Schedule.CheckMemoryCalendar(integrated.Schedule.Problem.BirIntent,
                new ScheduleMemoryPortConstraint("memory", 2, 1, 1, 0, true), 3, 0, 2).Feasible &&
            !integrated.Schedule.CheckMemoryCalendar(integrated.Schedule.Problem.BirIntent,
                memoryProfile, 3, 1, 2).Feasible,
            "schedule accepted changed memory-port capacity or nonzero wait allowance");
        byte[] badOpcode = image.ToArray(); badOpcode[0x0100] = 0;
        SemanticBirAdmissionResult badOpcodeAdmission = frontend.AdmitStepStage(Guid.NewGuid(), step, process, sta,
            0x0100, 0x5a, badOpcode, out BoundedRoslynHardwareFrontend.AdmittedStepStage? badOpcodeStage);
        bool badOpcodeRefused = !badOpcodeAdmission.Accepted && badOpcodeStage is null;
        Require(badOpcodeRefused, "shared-boundary candidate accepted a non-STA opcode");
        Console.WriteLine("FG05/06 SEM1/SEM2 current checks PASS (local candidate behavior; no independent approval/receipt).");
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

