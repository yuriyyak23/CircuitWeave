using CircuitWeave.Bindings;
using CircuitWeave.Frontend;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Export;
using CircuitWeave.Visualization.Publishing;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using System.Text.Json.Nodes;


namespace CircuitWeave.Cli;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", "studio-ram-graph-v2"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.studio-ram-structural-graph-capabilities/v1",
                graphSchema = StudioVisualizationSchemas.GraphV2,
                projectSchema = StudioVisualizationSchemas.Project,
                artifactId = StudioArtifactBundleExporter.StructuralGraphArtifactId,
                artifactKind = "structuralGraph",
                mediaType = StudioArtifactBundleExporter.StructuralGraphMediaType,
                maximumGraphBytes = StudioArtifactBundleExporter.MaximumStructuralGraphBytes,
                scope = "FinalUnrankedRamPublication",
                trust = "StructuralOnly",
                maximumHierarchyOccurrences = HwirStudioHierarchyProjection.MaximumOccurrences,
                maximumHierarchyRows = HwirStudioHierarchyProjection.MaximumRows,
                maximumHierarchyDepth = HwirStudioHierarchyProjection.MaximumDepth,
                maximumHierarchySegmentBytes = HwirStudioHierarchyProjection.MaximumSegmentBytes
            }));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", var structuralGraph] &&
            structuralGraph is "studio-structural-graph-v1" or "studio-structural-graph-v2" or "studio-scheduled-structural-graph-v2")
        {
            bool scheduled = structuralGraph == "studio-scheduled-structural-graph-v2";
            bool hierarchy = structuralGraph != "studio-structural-graph-v1";
            var capability = new
            {
                schema = scheduled ? "circuitweave.studio-scheduled-structural-graph-capabilities/v1" :
                    "circuitweave.studio-structural-graph-capabilities/" + (hierarchy ? "v2" : "v1"),
                graphSchema = hierarchy ? StudioVisualizationSchemas.GraphV2 : StudioVisualizationSchemas.Graph,
                projectSchema = StudioVisualizationSchemas.Project,
                artifactId = StudioArtifactBundleExporter.StructuralGraphArtifactId,
                artifactKind = "structuralGraph",
                mediaType = StudioArtifactBundleExporter.StructuralGraphMediaType,
                maximumGraphBytes = StudioArtifactBundleExporter.MaximumStructuralGraphBytes,
                scope = scheduled ? "FinalScheduledFixedBindingsPublication" : "FinalUnscheduledScalarPublication",
                trust = "StructuralOnly"
            };
            if (hierarchy)
            {
                JsonObject extended = System.Text.Json.JsonSerializer.SerializeToNode(capability)!.AsObject();
                extended["maximumHierarchyOccurrences"] = HwirStudioHierarchyProjection.MaximumOccurrences;
                extended["maximumHierarchyRows"] = HwirStudioHierarchyProjection.MaximumRows;
                extended["maximumHierarchyDepth"] = HwirStudioHierarchyProjection.MaximumDepth;
                extended["maximumHierarchySegmentBytes"] = HwirStudioHierarchyProjection.MaximumSegmentBytes;
                Console.WriteLine(extended.ToJsonString());
            }
            else Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(capability));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", "execution-models-v1"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.execution-models/v1", models = HardwareCompiler.ExecutionModels,
                modulo = "AnalyticalCertificatesOnly", targetMeasurements = "NotRun",
                publication = "NotRun", verification = "NotRun"
            }, System.Text.Json.JsonSerializerOptions.Web));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", "reopened-stage-v1"])
        {
            // Independent negotiation preserves the closed legacy Studio probes.
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.reopened-stage-capabilities/v1",
                resultSchema = "circuitweave.reopened-stage/v1", maximumBytes = 1024 * 1024,
                projectPin = "hardwarebridge/project-pin/v1", scalar = "scalar-resume-v2",
                scalarInput = "circuitweave.scalar-resume-input/v1", maximumInputBytes = 2 * 1024 * 1024,
                scheduleMaximumBytes = 1024 * 1024, requiresSelectionPin = true, requiresTransitionPin = true,
                transition = "transition-stage-v1", elastic = "elastic-v2",
                composition = "circuitweave.fixed-bindings/v2", maximumInlineCompositionBytes = 96 * 1024,
#if BRIDGE_PROJECT_PIN_V1
                projectSdk = OperatingSystem.IsWindows(),
#else
                projectSdk = false,
#endif
#if BRIDGE_TRANSITION_REUSE_V1
                transitionSdk = OperatingSystem.IsWindows(),
#else
                transitionSdk = false,
#endif
                requiresIsolatedHost = true, requiresCurrentInputLease = true,
                automaticRetry = false, hasFreshCscEvidence = false,
                statuses = new[] { "CandidateOnly", "BackendFailed" },
                publication = "NotRun", verification = "NotRun"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", "transition-stage-v1"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.transition-stage-capabilities/v1",
                resultSchema = "circuitweave.transition-stage-result/v1",
                stops = new[] { "hwir", "rtl" }, clockedRtl = "CandidateOnly",
                hostMethod = "CompileReopenedTransitionAsync",
#if BRIDGE_TRANSITION_REUSE_V1
                hostAvailable = OperatingSystem.IsWindows(),
#else
                hostAvailable = false,
#endif
                requiresCurrentInputLease = true, requiresTransitionPin = true,
                publication = "NotRun", verification = "NotRun"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", "project-reuse-v2"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.project-reuse-capabilities/v2",
                projectPin = "hardwarebridge/project-pin/v1", reuse = "hardwarebridge/project-request-reuse/v1",
                refusalSchema = "circuitweave.project-reuse-refusal/v1",
                hostMethod = "CompileReopenedAsync", hostFormats = new[] { "scalar-stage-v2", "elastic-v2" },
#if BRIDGE_PROJECT_PIN_V1
                hostAvailable = OperatingSystem.IsWindows(), atomicLeaseRevisionCheck = true,
#else
                hostAvailable = false, atomicLeaseRevisionCheck = false,
#endif
                conflictReason = "Stale", automaticRetry = false, requiresCurrentInputLease = true,
                hasFreshCscEvidence = false, publication = "NotRun", verification = "NotRun"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", "project-reuse-v1"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.project-reuse-capabilities/v1",
                projectPin = "hardwarebridge/project-pin/v1", reuse = "hardwarebridge/project-request-reuse/v1",
                ledgerOption = "--bridge-ledger-sha256", hostMethod = "CompileReopenedAsync",
#if BRIDGE_PROJECT_PIN_V1
                ledgerCheck = true, hostAvailable = OperatingSystem.IsWindows(),
#else
                ledgerCheck = false, hostAvailable = false,
#endif
                hostFormats = new[] { "scalar-stage-v2", "elastic-v2" },
                hasFreshCscEvidence = false, publication = "NotRun", verification = "NotRun"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", var reopenedMapping] &&
            reopenedMapping is "reopened-scalar-mapping-v3" or "reopened-scalar-mapping-v4")
        {
            bool v4 = reopenedMapping == "reopened-scalar-mapping-v4";
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = v4 ? "circuitweave.reopened-scalar-mapping-capabilities/v4" : "circuitweave.reopened-scalar-mapping-capabilities/v3",
                resultSchema = "circuitweave.reopened-stage/v1", format = v4 ? "scalar-mapping-v4" : "scalar-mapping-v3",
                composition = v4 ? "circuitweave.fixed-bindings/v4" : "circuitweave.fixed-bindings/v3", maximumInlineCompositionBytes = 96 * 1024,
                hostMethod = "ResumeApprovedAsync",
#if BRIDGE_PROJECT_PIN_V1 && BRIDGE_PROTECTED_DEPLOYMENT_V1
                hostAvailable = OperatingSystem.IsWindows(),
#else
                hostAvailable = false,
#endif
                stops = new[] { "schedule", "hwir", "rtl" },
                requiresIsolatedHost = true, requiresCurrentInputLease = true,
                automaticRetry = false, hasFreshCscEvidence = false,
                publication = "NotRun", verification = "NotRun"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", var mapping] &&
            mapping is "scalar-mapping-v3" or "scalar-mapping-v4")
        {
            bool v4 = mapping == "scalar-mapping-v4";
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = v4 ? "circuitweave.scalar-mapping-capabilities/v4" : "circuitweave.scalar-mapping-capabilities/v3",
                resultSchema = CSharpHlsCompileService.ScalarStageSchema,
                composition = v4 ? "circuitweave.fixed-bindings/v4" : "circuitweave.fixed-bindings/v3",
                scope = "StandaloneScalarRoots", architecture = "fixed", schedulePinRequired = true,
                maximumRoots = 16, maximumInlineCompositionBytes = 96 * 1024,
                stops = new[] { "schedule", "hwir", "rtl" },
                publication = "NotRun", verification = "NotRun", rtl = "CandidateOnly"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--fixed-binding-format", CSharpHlsCompileService.FixedBindingPublicationSchema])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.fixed-binding-publication-capabilities/v1",
                resultFormat = "compilation-v1", composition = CSharpHlsCompileService.FixedBindingPublicationSchema,
                artifactId = "fixed-bindings", scope = "StandaloneScalarRoots", architecture = "fixed",
                schedulePinRequired = true, maximumRoots = 16, maximumArtifactBytes = 96 * 1024,
                publication = "CandidateOnly", verification = "NotRun"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", "scalar-stage-v2"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.scalar-stage-capabilities/v2",
                resultSchema = CSharpHlsCompileService.ScalarStageSchema,
                architecture = "fixed", schedulePinRequired = true,
                stops = new[] { "bir", "architecture", "schedule", "hwir", "rtl" },
                outcomes = new[] { "CandidateOnly", "Refused", "BackendFailed" },
                publication = "NotRun", verification = "NotRun", rtl = "CandidateOnly"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", "elastic-v2"])
        {
            Console.WriteLine(CSharpHlsCompileService.PersistentElasticCapabilities());
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", "elastic-v1"])
        {
            Console.WriteLine(CSharpHlsCompileService.ElasticCapabilities());
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", "scalar-resume-v2"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.scalar-resume-capabilities/v2",
                resultSchema = CSharpHlsCompileService.ScalarStageSchema,
                refusalSchema = "circuitweave.project-reuse-refusal/v1",
                hostMethod = "ResumeScalarAsync", architecture = "fixed",
                scheduleMaximumBytes = 1024 * 1024, requiresCurrentInputLease = true,
                stops = new[] { "schedule", "hwir", "rtl" },
#if BRIDGE_PROJECT_PIN_V1
                hostAvailable = OperatingSystem.IsWindows(),
#else
                hostAvailable = false,
#endif
                automaticRetry = false, hasFreshCscEvidence = false,
                publication = "NotRun", verification = "NotRun"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", "scalar-resume-v1"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.scalar-resume-capabilities/v1",
                resultSchema = "circuitweave.compiler-stage-result/v1", architecture = "fixed",
                option = "--resume-compatible", keys = "semanticStageSha256,birStageSha256",
                stops = new[] { "schedule", "hwir", "rtl" }, authority = "HardwareBridge",
#if HARDWAREBRIDGE_CAPTURE_HOST
                available = true,
#else
                available = false,
#endif
                ambiguity = "Refused", missingSchedule = "Refused", publication = "NotRun",
                verification = "NotRun", rtl = "CandidateOnly"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", "ram-ranked-publication-cas-v1"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-ranked-publication-cas-capabilities/v1",
                resultFormat = "ram-ranked-publication-v1",
                expectedManifestPin = "--expected-manifest-sha256",
                missingManifestFlag = "--require-missing-manifest",
                missingManifestValue = "true",
                mismatch = "RefusedBeforePointerMove"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--ram-candidate-pin-format", CSharpHlsCompileService.RamCandidatePinFormat])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-candidate-pin-capabilities/v1",
                artifactId = CSharpHlsCompileService.RamCandidatePinArtifact,
                format = CSharpHlsCompileService.RamCandidatePinFormat,
                resultFormat = "ram-compilation-v2", maximumArtifactBytes = 4096
            }));
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities", "--result-format", "ram-ranked-publication-v1"])
        {
            Console.WriteLine(CSharpHlsCompileService.RankedPublicationCapabilities());
            return 0;
        }
        if (args is ["csharp-hls", "architecture-capabilities"])
        {
            Console.WriteLine(CSharpHlsCompileService.ArchitectureCapabilities());
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", var prefixFormat] &&
            prefixFormat is "ram-structural-prefix-v1" or "ram-structural-prefix-v2")
        {
            string version = prefixFormat.EndsWith("v2", StringComparison.Ordinal) ? "v2" : "v1";
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = $"circuitweave.ram-structural-prefix-capabilities/{version}",
                option = "--ram-prefix-budget-ms",
                resultSchema = version == "v2" ? CSharpHlsCompileService.RamSearchPrefixSchemaV2 : CSharpHlsCompileService.RamSearchPrefixSchema,
                maximumBudgetMilliseconds = RamArchitectureIntent.MaximumSeconds * 1000
            }));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", "ram-folded-publication-v1"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-folded-publication-capabilities/v1",
                resultSchema = "circuitweave.ram-folded-publication/v1",
                exactHwirParent = true,
                replayPins = new[] { "--writeback-certificate-sha256", "--writeback-hwir-sha256", "--writeback-memory-mapping-sha256" },
                pointerPreconditions = new[] { "--expected-manifest-sha256", "--require-missing-manifest" },
                status = "CandidateOnly", verification = "NotRun"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", var writeback] &&
            writeback is "ram-writeback-v1" or "ram-writeback-v2" or "ram-writeback-v3" or "ram-writeback-v4" or "ram-writeback-v5" or "ram-writeback-v6" or "ram-writeback-v7" or "ram-writeback-v8" or "ram-writeback-v9")
        {
            string version = writeback["ram-writeback-".Length..];
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-writeback-capabilities/" + version,
                resultSchema = "circuitweave.ram-writeback-stage-result/" + version,
                allocation = version is "v3" or "v4" or "v8" or "v9" ? "combinationalShared" : "dedicated", timeDomain = "EnabledCycles", exactHwirParent = true,
                loop = "single-deterministic-body-unconditional-latch",
                replayPin = "--writeback-certificate-sha256",
                stopAfter = new[] { "hwir", "rtl" }, publication = "NotRun", verification = "NotRun"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", var mappingReplay] &&
            mappingReplay is "ram-writeback-v7-replay-mapping-pin" or "ram-writeback-v9-replay-mapping-pin")
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-writeback-mapping-pin-capabilities/v1",
                format = mappingReplay == "ram-writeback-v9-replay-mapping-pin" ? "ram-writeback-v9" : "ram-writeback-v7",
                option = "--writeback-memory-mapping-sha256"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", var replayProbe] &&
            replayProbe is "ram-writeback-replay-hwir-v1" or "ram-writeback-replay-hwir-v2" or "ram-writeback-replay-hwir-v3" or "ram-writeback-replay-hwir-v4" or "ram-writeback-replay-hwir-v5" or "ram-writeback-replay-hwir-v6" or "ram-writeback-replay-hwir-v7")
        {
            string version = replayProbe["ram-writeback-replay-hwir-".Length..];
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-writeback-replay-hwir-capabilities/" + version,
                resultFormat = version switch { "v7" => "ram-writeback-v9", "v6" => "ram-writeback-v8", "v5" => "ram-writeback-v7", "v4" => "ram-writeback-v6", "v3" => "ram-writeback-v5", "v2" => "ram-writeback-v4", _ => "ram-writeback-v3" },
                hwirPin = "--writeback-hwir-sha256",
                replayPin = "--writeback-certificate-sha256",
                mismatch = "RefusedBeforeBackend"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", "memory-bir-snapshot-v2"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.memory-bir-snapshot-capabilities/v2",
                option = "--memory-bir-format",
                format = CSharpHlsProduceCommand.FrontendPinnedMemoryBirFormat,
                envelope = "circuitweave.memory-bir-snapshot/v2"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", "memory-bir-snapshot-v1"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.memory-bir-snapshot-capabilities/v1",
                option = "--memory-bir-format",
                format = CSharpHlsProduceCommand.SnapshotBoundMemoryBirFormat,
                envelope = "circuitweave.memory-bir-snapshot/v1"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", "ram-loop-v2"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-loop-capabilities/v2",
                nestedHeaders = true, preheadersPerHeader = 1, multipleUnconditionalLatches = true,
                combinedIterationBudget = "product(trips+1)-1",
                cyclicHelperContinuation = "unchecked-int32-left-chain",
                conditionalLatchesWithForwardExit = true, cyclicIdentityTailCall = true,
                induction = "int32", commonConstantStride = true, inclusiveSupported = true,
                bounds = new[] { "constant", "byte", "sbyte", "masked-int32", "masked-byte", "masked-sbyte" },
                maximumEnabledEdges = RamLoopBound.LogicalEdgeLimit,
                maximumPhysicalPhases = RamAllocationPlan.MaximumPhysicalPhases,
                sdkMaximumBankElements = RamAllocationPlan.MaximumBankElements,
                publishedMaximumBankElements = RamAllocationPlan.MaximumPublishedBankElements,
                multipleLatchWritebackOverlap = false,
                timing = "SingleFlight", independentVerification = "NotRun"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", "ram-loop-v1"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-loop-capabilities/v1",
                explorationFormat = "ram-structural-v3", backedges = 1,
                induction = "int32", initialValue = 0, stride = 1, inclusiveSupported = true,
                maximumEnabledEdges = RamLoopBound.LogicalEdgeLimit,
                maximumPhysicalPhases = RamAllocationPlan.MaximumPhysicalPhases,
                sdkMaximumBankElements = RamAllocationPlan.MaximumBankElements,
                publishedMaximumBankElements = RamAllocationPlan.MaximumPublishedBankElements,
                timing = "SingleFlight", independentVerification = "NotRun",
                // Upper bounds only. Actual admissibility depends on CFG, storage and reservations.
                phaseLimits = Enumerable.Range(1, RamAllocationPlan.MaximumPhysicalPhases)
                    .Select(n => new { phases = n, maximumTrips = RamLoopBound.TripCapacity(n) })
            }));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", "ram-folded-search-stop-file-v1"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-folded-search-stop-file-capabilities/v1",
                resultFormat = "ram-folded-search-v2", option = "--ram-cooperative-stop-file",
                fileName = "ram-stop-request", status = "Cancelled", exitCode = 130, publication = "NotRun"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", "ram-folded-search-cancellation-v1"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-folded-search-cancellation-capabilities/v1",
                resultFormat = "ram-folded-search-v2", resultSchema = CSharpHlsCompileService.RamFoldedSearchSchemaV2,
                status = "Cancelled", exitCode = 130, transport = "Cooperative", publication = "NotRun"
            }));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", var foldedFormat] &&
            foldedFormat is "ram-folded-search-v1" or "ram-folded-search-v2")
        {
            bool prefix = foldedFormat == "ram-folded-search-v2";
            JsonObject capability = System.Text.Json.JsonSerializer.SerializeToNode(new
            {
                schema = prefix ? "circuitweave.ram-folded-search-capabilities/v2" : "circuitweave.ram-folded-search-capabilities/v1",
                resultSchema = prefix ? CSharpHlsCompileService.RamFoldedSearchSchemaV2 : CSharpHlsCompileService.RamFoldedSearchSchema,
                resultFormat = foldedFormat, baseResultFormat = "ram-structural-v5",
                stopAfter = "hwir", searchResume = "Bir",
                maximumBytes = RamArchitectureIntent.MaximumReportBytes,
                maximumSeconds = RamArchitectureIntent.MaximumSeconds,
                replayPins = new[] { "certificate", "hwir", "mapping" },
                publication = "NotRun", verification = "NotRun"
            }, System.Text.Json.JsonSerializerOptions.Web)!.AsObject();
            if (prefix)
            {
                capability["budgetOption"] = "--ram-prefix-budget-ms";
                capability["partialStatus"] = "SearchExhausted";
            }
            Console.WriteLine(capability.ToJsonString());
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", "ram-structural-v5"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-structural-capabilities/v5",
                resultSchema = CSharpHlsCompileService.RamComparisonSchema,
                resultFormat = "ram-structural-v5",
                baseResultFormat = "ram-structural-v3",
                stopAfter = "hwir",
                maximumBytes = RamArchitectureIntent.MaximumReportBytes,
                maximumSeconds = RamArchitectureIntent.MaximumSeconds,
                searchResume = "Bir",
                mappingScope = "RegisterBankPorts",
                publication = "NotRun"
            }, System.Text.Json.JsonSerializerOptions.Web));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", "ram-structural-v4"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-structural-capabilities/v4",
                resultSchema = CSharpHlsCompileService.RamPortLineageSchema,
                resultFormat = "ram-structural-v4",
                baseResultFormat = "ram-structural-v3",
                stopAfter = "hwir",
                maximumBytes = RamArchitectureIntent.MaximumReportBytes,
                maximumSeconds = RamArchitectureIntent.MaximumSeconds,
                searchResume = "Bir",
                mappingScope = "RegisterBankPorts",
                publication = "NotRun"
            }, System.Text.Json.JsonSerializerOptions.Web));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", "ram-structural-v3"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-structural-capabilities/v3",
                resultSchema = "circuitweave.ram-structural-exploration/v3",
                resultFormat = "ram-structural-v3", stopAfter = "hwir",
                maximumBytes = RamArchitectureIntent.MaximumReportBytes,
                maximumPairs = RamCapacitySearch.MaximumPairs, maximumSeconds = RamArchitectureIntent.MaximumSeconds,
                baseSelections = RamExplorationCapabilities.Current.BaseSelections,
                stagedPolicies = RamArchitectureIntent.SupportedPolicies, channelPattern = "addN,mulM",
                selectionSeparator = "/", executionModel = "TransactionFsm", timingUnit = "enabledEdges",
                bounds = new[] { "--ram-max-edges", "--ram-max-ii", "--ram-operator-budget" },
                searchResume = "Bir", budgetPublication = false, verification = "NotRun",
                stagedStops = new { architecture = "temporal", stopAfter = new[] { "architecture", "hwir" },
                    resultSchema = "circuitweave.memory-stage-result/v1", publication = "NotRun" },
                registeredTiming = CircuitWeave.Frontend.RamAllocationPlan.UnitTiming("v1-reg-add"),
                splitMultiplyTiming = CircuitWeave.Frontend.RamAllocationPlan.UnitTiming("mul3"),
                storage = "RegisterBank", targetMeasurements = "NotRun",
                stagedPublication = new { resultFormat = "ram-compilation-v2", resultSchema = CSharpHlsCompilationResult.RamSchemaV2, architecture = "temporal",
                    resume = new[] { "Architecture", "Hwir" }, rtl = "CandidateOnly",
                    allocation = "circuitweave.ram-allocation/v2", lineage = "circuitweave.ram-architecture-lineage/v2" }
            }, System.Text.Json.JsonSerializerOptions.Web));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities", "--result-format", var format] &&
            format is "ram-structural-v1" or "ram-structural-v2")
        {
            string version = format == "ram-structural-v2" ? "v2" : "v1";
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = $"circuitweave.ram-structural-capabilities/{version}",
                resultSchema = $"circuitweave.ram-structural-exploration/{version}",
                resultFormat = format, stopAfter = "hwir", maximumBytes = 8 * 1024 * 1024,
                maximumPairs = RamCapacitySearch.MaximumPairs, budgetPublication = false
            }));
            return 0;
        }
        if (args is ["csharp-hls", "ram-capabilities"])
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(RamExplorationCapabilities.Current,
                new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }));
            return 0;
        }
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "open-ram-variants")
            return CSharpHlsOpenRamVariantsCommand.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "compare-ram-variants")
            return CSharpHlsOpenRamVariantsCommand.Run(args, compare: true);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "inventory-ram-generations")
            return CSharpHlsOpenRamVariantsCommand.Run(args, inventory: true);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "inventory-ram-generations-multi")
            return CSharpHlsOpenRamVariantsCommand.RunMulti(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] is "dual-root-export" or "dual-root-inspect")
            return await CSharpHlsCompileService.RunDualRootAsync(args).ConfigureAwait(false);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "produce")
            return await CSharpHlsProduceCommand.RunAsync(args).ConfigureAwait(false);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "attach-rtl-lineage")
            return CSharpHlsAttachRtlLineageCommand.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "validate-retained-handoff")
            return CSharpHlsRetainedHandoffValidatorV1.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "request-from-capture")
            return CSharpHlsSemanticRequestCommand.Run(args);
        if (args is ["csharp-hls", "prepare-local-packed-transition-v1", var packedManifest, var packedManifestSha,
            var packedSnapshot, var packedContext, var packedContextSha, var packedCompanion, var packedCompanionSha, var packedResult])
            return CSharpHlsLocalRequestFactory.Bind(packedManifest, packedManifestSha, packedSnapshot,
                packedContext, packedContextSha, packedResult, packedCompanion: (packedCompanion, packedCompanionSha));
        if (args is ["csharp-hls", "compile-local-packed-transition-v1", var compilePackedManifest, var compilePackedManifestSha,
            var compilePackedSnapshot, var compilePackedContext, var compilePackedContextSha, var compilePackedCompanion,
            var compilePackedCompanionSha, var compilePackedReceipt, var compilePackedReceiptSha, var compilePackedResult])
            return CSharpHlsLocalRequestFactory.Bind(compilePackedManifest, compilePackedManifestSha, compilePackedSnapshot,
                compilePackedContext, compilePackedContextSha, compilePackedResult,
                packedCompanion: (compilePackedCompanion, compilePackedCompanionSha),
                preparedBinding: (compilePackedReceipt, compilePackedReceiptSha));
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "exact-capture-bind")
            return CSharpHlsExactCaptureBindingV1.Run(args);
        if (args is ["csharp-hls", "verify-local-policy", var policyPath, var policyDigest])
            return CSharpHlsLocalRequestFactory.VerifyPolicy(policyPath, policyDigest);
        if (args is ["csharp-hls", "lower-local-hwir", var localMlirInput, var localMlirInputSha, var localMlirCanonicalSha, var localMlirOutput])
            return CSharpHlsLocalRequestFactory.VerifyLocalHwir(localMlirInput, localMlirInputSha, localMlirCanonicalSha, localMlirOutput);
        if (args is ["csharp-hls", "inspect-clocked-parity" or "prepare-clocked-parity" or "reopen-clocked-parity", ..])
            return ClockedParityCommand.Run(args);
        if (args is ["csharp-hls", "prepare-guarded-ram-rtl" or "inspect-guarded-ram-rtl", ..])
            return GuardedRamRtlInspectCommand.Run(args);
        if (args is ["csharp-hls", "inspect-guarded-ram-circt-mlir", ..])
            return GuardedRamCirctInspectCommand.Run(args);
        if (args is ["csharp-hls", "prepare-guarded-ram-circt-parity" or "inspect-guarded-ram-circt-parity"
            or "prepare-guarded-ram-circt-probe-parity" or "inspect-guarded-ram-circt-probe-parity", ..])
            return GuardedRamCirctParityCommand.Run(args);
        if (args is ["csharp-hls", "prepare-guarded-ram-circt-probe" or "export-guarded-ram-circt-probe" or "inspect-guarded-ram-circt-probe", ..])
            return await GuardedRamCirctProbeCommand.RunAsync(args).ConfigureAwait(false);
        if (args is ["csharp-hls", "verify-local-hwir", var localHwir, var localHwirSha, var canonicalHwirSha])
            return CSharpHlsLocalRequestFactory.VerifyLocalHwir(localHwir, localHwirSha, canonicalHwirSha);
        if (args is ["csharp-hls", "prepare-local-scalar", var localPrepareIndex, var localPreparePin,
            var localPrepareSnapshot, var localPrepareContext, var localPrepareContextPin, var localPrepareResult])
            return CSharpHlsLocalRequestFactory.Bind(localPrepareIndex, localPreparePin, localPrepareSnapshot,
                localPrepareContext, localPrepareContextPin, localPrepareResult, prepareScalar: true);
        if (args is ["csharp-hls", "resume-local-scalar", var resumeIndex, var resumeIndexPin,
            var resumeSnapshot, var resumeContext, var resumeContextPin, var resumeResult,
            var resumeBir, var resumeBirPin, var resumeInputsPin])
            return CSharpHlsLocalRequestFactory.Bind(resumeIndex, resumeIndexPin, resumeSnapshot,
                resumeContext, resumeContextPin, resumeResult, compile: true,
                checkpoint: (resumeBir, resumeBirPin, resumeInputsPin));
        if (args is ["csharp-hls", "compile-local-scalar", var localCompileIndex, var localCompilePin,
            var localCompileSnapshot, var localContext, var localContextPin, var localResult])
            return CSharpHlsLocalRequestFactory.Bind(localCompileIndex, localCompilePin, localCompileSnapshot,
                localContext, localContextPin, localResult, compile: true);
        if (args is ["csharp-hls", "bind-local-snapshot", var localIndex, var localIndexPin,
            var localSnapshot, var semanticContext, var semanticContextPin, var localBinding])
            return CSharpHlsLocalRequestFactory.Bind(localIndex, localIndexPin, localSnapshot,
                semanticContext, semanticContextPin, localBinding);
        if (args is ["csharp-hls", "snapshot-local-capture", var usageManifest, var usageDigest, var usageOutput,
            "--include-csc-job-usage"])
            return CSharpHlsLocalRequestFactory.Create(usageManifest, usageDigest, usageOutput, includeCscUsage: true);
        if (args is ["csharp-hls", "snapshot-local-capture", var usageSelectedManifest, var usageSelectedDigest, var usageSelectedOutput,
            "--semantic-context", var usageContext, "--semantic-context-sha256", var usageContextPin, "--include-csc-job-usage"])
            return CSharpHlsLocalRequestFactory.Create(usageSelectedManifest, usageSelectedDigest, usageSelectedOutput,
                usageContext, usageContextPin, includeCscUsage: true);
        if (args is ["csharp-hls", "snapshot-local-capture", var selectedManifest, var selectedDigest, var selectedOutput,
            "--semantic-context", var selectedContext, "--semantic-context-sha256", var selectedContextPin])
            return CSharpHlsLocalRequestFactory.Create(selectedManifest, selectedDigest, selectedOutput, selectedContext, selectedContextPin);
        if (args is ["csharp-hls", "snapshot-local-capture", var localManifest, var localDigest, var localOutput])
            return CSharpHlsLocalRequestFactory.Create(localManifest, localDigest, localOutput);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "verify-local-capture")
            return await CSharpHlsCompileService.VerifyLocalCaptureAsync(args).ConfigureAwait(false);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "bind-companion")
            return CSharpHlsCompanionBindCommand.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "capture-project")
            return CSharpHlsProjectCaptureCommand.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "resolve-target-analyzers")
            return CSharpHlsTargetResolvedAnalyzerInventoryV1Command.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "resolve-target-analyzers-v2")
            return CSharpHlsTargetResolvedAnalyzerInventoryV1Command.RunV2(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "resolve-target-analyzers-v3")
            return CSharpHlsTargetResolvedAnalyzerInventoryV1Command.RunV3(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "classify-analyzer-roles")
            return CSharpHlsAnalyzerPeRoleClassificationCommand.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "classify-analyzer-roles-v2")
            return CSharpHlsAnalyzerPeRoleClassificationCommand.RunV2(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "classify-analyzer-roles-v3")
            return CSharpHlsAnalyzerPeRoleClassificationCommand.RunV3(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "runtime-binding-closure")
            return CSharpHlsRuntimeBindingClosureCommand.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "runtime-binding-closure-v2")
            return CSharpHlsRuntimeBindingClosureCommand.RunV2(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "runtime-binding-closure-v3")
            return CSharpHlsRuntimeBindingClosureCommand.RunV3(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "csc-analyzer-invocation-crosswalk")
            return CSharpHlsCscAnalyzerInvocationCrosswalkDiagnosticV1.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "csc-analyzer-invocation-crosswalk-v2")
            return CSharpHlsCscAnalyzerInvocationCrosswalkDiagnosticV2.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "csc-analyzer-invocation-crosswalk-v3")
            return CSharpHlsCscAnalyzerInvocationCrosswalkDiagnosticV3.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "analyzer-timing-diagnostic-v1")
            return CSharpHlsAnalyzerTimingDiagnosticV1.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "verify-retained-analyzer-capture")
            return CSharpHlsRetainedAnalyzerCaptureDiagnosticReaderV1.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "verify-retained-analyzer-capture-v2")
            return CSharpHlsRetainedAnalyzerCaptureDiagnosticReaderV2.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "review-imports")
            return CSharpHlsImportReviewCommand.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "review-import-effects")
            return CSharpHlsImportEffectCrosswalkV1.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "generator-request")
            return CSharpHlsGeneratorRequestCommand.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "generator-host-pins")
            return CSharpHlsGeneratorHostPinsCommand.Run(args);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "generator-observe")
            return await CSharpHlsGeneratorObserveCommand.RunAsync(args).ConfigureAwait(false);
        if (args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "attach-generated")
            return CSharpHlsGeneratedSourceAttachCommand.Run(args);
        if (args.Length > 0 && args[0] == "pipeline")
            return await ProductionPipelineCommand.RunAsync(args).ConfigureAwait(false);
        if (args.Length >= 2 && args[0] == "bridge" && args[1] == "audit-body-facts")
            return ObservedBodyFactsAudit.Run(args);
        if (args.Length >= 2 && args[0] == "bridge" && args[1] == "audit-csc-response")
            return await CscResponseAuditCli.RunAsync(args).ConfigureAwait(false);
        if (args.Length >= 2 && args[0] == "bridge" && args[1] == "inspect")
            return BridgeSidecarImportCli.Run(args);
        if (args.Length >= 2 && args[0] == "bridge" && args[1] == "capture-csc-outputs")
            return BridgeOutputCaptureCommand.Run(args);
        if (args.Length >= 2 && args[0] == "bridge" && args[1] == "produce-csc-generated-order")
            return GeneratedSourceOrderCommand.Run(args);
        if (args.Length >= 2 && args[0] == "bridge" && args[1] == "produce-csc-output-manifest")
            return CscOutputManifestCommand.Run(args);
        if (args.Length >= 2 && args[0] == "bridge" && args[1] == "produce-csc-output-profile")
            return CscOutputProfileCommand.Run(args);
        if (args.Length > 0 && (args[0] is "candidate" or "hwir" ||
            args.Length >= 2 && args[0] == "studio" && args[1] is "publish-addword" or "publish-subword" or "publish-multiplyword" or "publish-working-addword" or "publish-working-subword" or "publish-working-multiplyword" or "publish-working-word-dispatch" or "publish-scheduler-prefix" or "publish-scheduler-cycle-counter" or "publish-scheduler-outer-gate-refresh" or "publish-csr-access"))
            return await CandidateCliWorkflow.RunAsync(args).ConfigureAwait(false);
        if (args.Length == 1 && args[0] is "--help" or "-h" or "help")
        {
            Console.WriteLine("""
                CircuitWeave Core-only CLI — .NET 11. Legacy source-specific candidate commands require explicit pinned BridgeHwir compatibility.
                Available:
                  csharp-hls capture-project --project <absolute.csproj> --tfm <net10.0|net11.0> --configuration <Debug|Release> --reference-pack <matching-ref-dir> --output <new-capture.json> [--dotnet-root <pinned-sdk-root>] [--graph-root <absolute-dir>]
                  csharp-hls resolve-target-analyzers --project <csproj> --project-capture <capture-v7.json> --project-assets <project.assets.json> --run-manifest <run-manifest.json> --run-manifest-sha256 <external-sha256> --package-root <restored-package-root> --output <new-inventory.json> [--dotnet-root <pinned-sdk-root>]
                  csharp-hls resolve-target-analyzers-v2 --run-manifest <run-manifest-v6.json> --run-manifest-sha256 <external-sha256> --output <new-inventory.json>
                      DiagnosticOnly resolver inventory; no restore, CoreCompile, Csc, request admission or compiler-input claim.
                  csharp-hls classify-analyzer-roles --run-manifest <run-manifest.json> --run-manifest-sha256 <external-sha256> --target-inventory <inventory-v1.json> --target-inventory-sha256 <external-sha256> --dotnet-root <pinned-dotnet-root> --output <new-report.json>
                  csharp-hls classify-analyzer-roles-v2 --run-manifest <run-manifest-v6.json> --run-manifest-sha256 <external-sha256> --target-inventory <inventory-v1.json> --target-inventory-sha256 <external-sha256> --dotnet-root <pinned-dotnet-root> --output <new-report.json>
                      DiagnosticOnly PE role classification of exact Csc analyzer images against one pinned Roslyn contract image; no dependency-closure or generator-execution claim.
                  csharp-hls runtime-binding-closure --run-manifest <run-manifest.json> --run-manifest-sha256 <external-sha256> --target-inventory <inventory.json> --target-inventory-sha256 <external-sha256> --role-report <roles.json> --role-report-sha256 <external-sha256> --dotnet-root <absolute-sdk-root> --output <new-report.json>
                  csharp-hls runtime-binding-closure-v2 --run-manifest <run-manifest-v6.json> --run-manifest-sha256 <external-sha256> --target-inventory <inventory.json> --target-inventory-sha256 <external-sha256> --role-report <roles.json> --role-report-sha256 <external-sha256> --dotnet-root <absolute-sdk-root> --output <new-report.json>
                      DiagnosticOnly runtime AssemblyRef/binder graph with exact image/path pins; does not establish mapped bytes, SDK closure, callbacks, signed output, or admission.
                  csharp-hls csc-analyzer-invocation-crosswalk --run-manifest <manifest.json> --run-manifest-sha256 <external-sha256> --target-inventory <inventory.json> --target-inventory-sha256 <external-sha256> --role-report <roles.json> --role-report-sha256 <external-sha256> --output <new-report.json>
                  csharp-hls analyzer-timing-diagnostic-v1 --run-manifest <manifest-v6.json> --run-manifest-sha256 <external-sha256> --output <new-report.json>
                      Parse the exact pinned Russian Csc /reportanalyzer generator timing table; compiler-reported only, never admission or callback proof.
                  csharp-hls verify-retained-analyzer-capture --bundle <bundle-dir> --receipt-sha256 <external-sha256> --output <new-report.json>
                      DiagnosticOnly comparison of Csc analyzer roots against evaluated generator inputs, target images and PE roles; never admits generator evidence.
                  csharp-hls verify-retained-analyzer-capture-v2 --bundle <bundle-dir> --receipt-sha256 <external-sha256> --output <new-report.json>
                      DiagnosticOnly verification of a v2 retained bundle bound to captured-run v7; never establishes response consumption or analyzer execution.
                  csharp-hls review-imports --project <absolute.csproj> --graph-root <absolute-dir> --output <new-review.json>
                      Static bounded import review only: no SDK/MSBuild evaluation, capture, or request; all effects remain Unreviewed/NotAdmitted.
                  csharp-hls review-import-effects --review <review-v1-or-v2.json> --review-sha256 <external-pin> --output <new-crosswalk.json>
                      Static Update fact crosswalk only; item matching, conditions, update order and package restore remain Unknown/NotAdmitted.
                  csharp-hls request-from-capture --capture <capture.json> --capture-sha256 <sha256> --context <semantic-context-v1.json> --output <new-request.json> [--generator-attestation-public-key <pinned-public.pem> --generator-attestation-public-key-sha256 <sha256> --generator-attestation-key-id <id>]
                  csharp-hls exact-capture-bind --evaluation <evaluation.json> --evaluation-sha256 <sha256> --contract <contract.md> --contract-sha256 <sha256> --contract-manifest <pins.json> --contract-manifest-sha256 <sha256> --evidence-root <pack-dir> --capture <capture.json> --capture-sha256 <sha256> --context <semantic-context-v1.json> --context-sha256 <sha256> --request <request.json> --request-sha256 <sha256> --output <new-binding.json>
                      Verify candidate evaluation bytes against Core capture, typed context and canonical request; result remains CandidateOnly/NotEstablished.
                  csharp-hls bind-companion --capture <observed-capture.json> --capture-sha256 <sha256> --context <semantic-context-v1.json> --output <new-bound-context.json> [--generator-attestation-public-key <pinned-public.pem> --generator-attestation-public-key-sha256 <sha256> --generator-attestation-key-id <id>]
                  csharp-hls generator-request --capture <capture.json> --capture-sha256 <sha256> --pins <host-pins.json> --output <new-request.json> [--project-id <captured-leaf-project-id>]
                  csharp-hls generator-host-pins --runtime-root <sdk-root> --driver-root <core-root> --bwrap <absolute-file> --cpu-quota-micros <n> --cpu-period-micros <n> --memory-bytes <n> --processes <n> --wall-ms <n> --max-generated-sources <n> --max-generated-bytes <n> --max-output-bytes <n> --output <new-host-pins.json>
                  csharp-hls generator-observe --request <frozen-request.json> --request-sha256 <sha256> --input-snapshot-sha256 <sha256> --runtime-root <absolute-dir> --driver-root <absolute-dir> --bwrap <absolute-file> --cgroup-root <delegated-cgroup-dir> --staging-root <private-dir> --host-budget-attestation <absolute-json> --host-budget-attestation-sha256 <external-sha256> --signing-key <root-protected-p256-private-pem> --signing-key-id <trusted-key-id> --attestation-output <new-attestation.json> --output <new-manifest.json>
                  csharp-hls attach-generated --capture <capture.json> --capture-sha256 <sha256> --request <frozen-request.json> --request-sha256 <sha256> --manifest <observer-manifest.json> --manifest-sha256 <sha256> --output <new-capture.json> [--project-id <captured-leaf-project-id>]
                      generator-observe executes only on a qualified Linux host; result remains StructuralOnly/NotEstablished.
                  csharp-hls dual-root-export --composition <absolute-json> --composition-sha256 <pin>
                  csharp-hls dual-root-inspect [--dual-elastic-require-coverage true|round-robin-v2|joint-reset-v3|shared-slot-v4] --composition <absolute-json> --composition-sha256 <pin> --dual-elastic-export <identity> --dual-elastic-expectations <json> --dual-elastic-trace <json> --dual-elastic-vectors <json> [--dual-elastic-host <json> --dual-elastic-capture <json>]
                      Supply each --dual-elastic-* path with its matching -sha256 option. Composition schema cw.dual-root-request/v1.
                      With pinned Host and capture inputs, --include-replay-summary true reports per-worker replay and coverage.
                  csharp-hls produce --request <json> --request-sha256 <sha256> --workspace <existing-directory> --producer-image-sha256 <sha256> --producer-source-snapshot-sha256 <sha256> [--generator-attestation-public-key <pem> --generator-attestation-public-key-sha256 <sha256> --generator-attestation-key-id <id>]
                  csharp-hls attach-rtl-lineage --publication <v5 studio.project.json> --evidence <verified source-HWIR-RTL evidence JSON> --output <new publication directory>
                  csharp-hls prepare-guarded-ram-rtl --plan <absolute-json> --plan-sha256 <pin> --vectors <absolute-json> --vectors-sha256 <pin> --host-profile <absolute-json> --host-profile-sha256 <pin>
                  csharp-hls inspect-guarded-ram-rtl --plan <absolute-json> --plan-sha256 <pin> --vectors <absolute-json> --vectors-sha256 <pin> --host-profile <absolute-json> --host-profile-sha256 <pin> --shared-capture <absolute-json> --shared-capture-sha256 <pin> --separate-capture <absolute-json> --separate-capture-sha256 <pin>
                  csharp-hls inspect-guarded-ram-circt-mlir --report <absolute-json> --report-sha256 <pin> --pair-pins <absolute-json> --pair-pins-sha256 <pin> --vectors-sha256 <pin> [--sv-export <absolute-json> --sv-export-sha256 <pin>]
                  csharp-hls prepare-guarded-ram-circt-parity --plan <absolute-json> --plan-sha256 <pin> --vectors <absolute-json> --vectors-sha256 <pin> --host-profile <absolute-json> --host-profile-sha256 <pin> --report <absolute-json> --report-sha256 <pin> --pair-pins <absolute-json> --pair-pins-sha256 <pin> --sv-export <absolute-json> --sv-export-sha256 <pin>
                  csharp-hls prepare-guarded-ram-circt-probe --plan <absolute-json> --plan-sha256 <pin> --vectors <absolute-json> --vectors-sha256 <pin> --host-profile <absolute-json> --host-profile-sha256 <pin> --report <absolute-json> --report-sha256 <pin> --pair-pins <absolute-json> --pair-pins-sha256 <pin>
                  csharp-hls export-guarded-ram-circt-probe <same options> --probe <absolute-json> --probe-sha256 <pin> --request <absolute-json> --request-sha256 <pin> --clocked-firtool <absolute-linux-path> --workspace <absolute-linux-directory>
                  csharp-hls inspect-guarded-ram-circt-probe <same export options> --sv-export <absolute-json> --sv-export-sha256 <pin>
                  csharp-hls prepare-guarded-ram-circt-probe-parity <same options as inspect-guarded-ram-circt-probe> [--probe-timing <absolute-json> --probe-timing-sha256 <pin>]
                      [--probe-vcd true]
                  csharp-hls inspect-guarded-ram-circt-probe-parity <same options> <four pinned parity captures>
                      [--probe-vcd true]
                      [--bank-observation <json> --bank-observation-sha256 <pin>]
                      [--bank-waveform-map <json> --bank-waveform-map-sha256 <pin> <four pinned --<side>-vcd files>]
                  csharp-hls inspect-guarded-ram-circt-parity --plan <absolute-json> --plan-sha256 <pin> --vectors <absolute-json> --vectors-sha256 <pin> --host-profile <absolute-json> --host-profile-sha256 <pin> --report <absolute-json> --report-sha256 <pin> --pair-pins <absolute-json> --pair-pins-sha256 <pin> --sv-export <absolute-json> --sv-export-sha256 <pin> --shared-capture <absolute-json> --shared-capture-sha256 <pin> --separate-capture <absolute-json> --separate-capture-sha256 <pin> --shared-circt-capture <absolute-json> --shared-circt-capture-sha256 <pin> --separate-circt-capture <absolute-json> --separate-circt-capture-sha256 <pin>
                      For final scalar publications, --studio-graph-format cwstudio.graph/v1|cwstudio.graph/v2 includes the composed structural graph; v2 includes exact HWIR occurrences.
                      For a final scheduled fixed compilation-v1 publication, --fixed-binding-format circuitweave.fixed-bindings/v4 adds the pinned fixed-bindings artifact.
                  csharp-hls ram-capabilities --result-format memory-bir-snapshot-v1
                  Ranked RAM publication (ram-ranked-publication-v1) accepts --expected-manifest-sha256 <approved-sha256> or --require-missing-manifest true.
                  csharp-hls produce ... --result-format ram-writeback-v1|ram-writeback-v2|ram-writeback-v3|ram-writeback-v4|ram-writeback-v5|ram-writeback-v6|ram-writeback-v7|ram-writeback-v8|ram-writeback-v9 --stage-store <private-directory> --resume-stage <hwir-checkpoint-sha256> --stop-after hwir|rtl [--clocked-rtl CandidateOnly] [--writeback-certificate-sha256 <approved-sha256>] [--writeback-hwir-sha256 <approved-sha256>]
                  csharp-hls produce ... --result-format ram-folded-publication-v1 --stage-store <private-directory> --resume-stage <approved-parent-hwir-checkpoint-sha256> --clocked-rtl CandidateOnly --writeback-certificate-sha256 <approved-sha256> --writeback-hwir-sha256 <approved-sha256> --writeback-memory-mapping-sha256 <approved-sha256> (--expected-manifest-sha256 <approved-sha256> | --require-missing-manifest true) [--architecture temporal --architecture-unit <approved-selection>]
                    v3 and v4 require --architecture temporal --architecture-unit <shared-policy>. v5 selects dedicated full-BIR writeback. v3 through v5 accept --writeback-hwir-sha256 <approved-sha256> with the certificate replay pin.
                    v6 through v9 support initial discovery at HWIR. Replay at HWIR or RTL requires --writeback-certificate-sha256 and --writeback-hwir-sha256, both lowercase.
                    v7 and v9 accept --writeback-memory-mapping-sha256 <approved-sha256> with both replay pins. Core checks the mapping pin before RTL emission.
                  csharp-hls produce ... --stage-store <private-directory> --memory-bir-format snapshot-bound-v1 [--resume-stage <checkpoint-sha256>]
                  csharp-hls validate-retained-handoff --handoff <retained-handoff.json> [--output <new validation-report.json>]
                  pipeline inspect --session <owned-absolute-leaf> --session-sha256 <external-sha256> --stage-sha256 <external-sha256> --source-sha256 <current-sha256> --lock-sha256 <current-sha256> --target-sha256 <current-sha256> --toolchain-file <current-toolchain-json>
                      Read-only pinned receipt assessment: RequiresExecution/InputsInvalidated, always exit 2; never replays evidence.
                  pipeline inspect-cpu-window --stage-root <absolute-directory> --manifest-sha256 <external-pin> --pins <absolute-json> --pins-sha256 <external-pin> [--include-calendar true] [--include-retirement-state true]
                  pipeline compare-cpu-window --stage-root <absolute-directory> --manifest-sha256 <pin> --pins <absolute-json> --pins-sha256 <pin> --baseline-manifest-sha256 <pin> --baseline-pins <absolute-json> --baseline-pins-sha256 <pin> --change <target|compilation|target-clock|target-fu-budget|target-fu-capacity|target-fu-ii|target-ram-read-latency|target-ram-ii|source|reference|options> [--baseline-request <absolute-json> --request <absolute-json>] [--include-calendar true]
                  pipeline inspect-cpu-physical --stage-root <absolute-directory> --manifest-sha256 <external-pin> --pins <absolute-json> --pins-sha256 <external-pin> --dedicated-physical <absolute-json> --dedicated-physical-sha256 <external-pin> --shared-physical <absolute-json> --shared-physical-sha256 <external-pin> [--mapping-capture <absolute-json> --mapping-capture-sha256 <external-pin> [--mapping-tools <absolute-json> --mapping-tools-sha256 <external-pin>]]
                  pipeline inspect-cpu-rtl --stage-root <absolute-directory> --manifest-sha256 <external-pin> --pins <absolute-json> --pins-sha256 <external-pin> --rtl-capture <absolute-json> --rtl-capture-sha256 <external-pin> [--include-retirement-state true]
                  pipeline inspect-cpu-step-rtl --request <absolute-json> --request-sha256 <external-pin> --cpu-input <absolute-json> --cpu-input-sha256 <external-pin> --host-profile <absolute-json> --host-profile-sha256 <external-pin> --rtl-capture <absolute-json> --rtl-capture-sha256 <external-pin> [--expected <absolute-json> --expected-sha256 <external-pin> [--memory-observation <absolute-json> --memory-observation-sha256 <external-pin>]]
                  pipeline inspect-cpu-step-mlir --request <absolute-json> --request-sha256 <external-pin> --cpu-input <absolute-json> --cpu-input-sha256 <external-pin> --step-bus-plan <profile>
                  pipeline export-cpu-step-circt --request <absolute-json> --request-sha256 <external-pin> --cpu-input <absolute-json> --cpu-input-sha256 <external-pin> --step-bus-plan <profile> --expected-hwir-sha256 <pin> --expected-mlir-sha256 <pin> --expected-plan-sha256 <pin> --clocked-firtool <absolute-linux-path> --workspace <absolute-directory> --producer-image-sha256 <pin> --producer-source-snapshot-sha256 <pin>
                  pipeline inspect-cpu-step-circt --request <absolute-json> --request-sha256 <external-pin> --cpu-input <absolute-json> --cpu-input-sha256 <external-pin> --step-bus-plan <profile> --export <absolute-json> --export-sha256 <pin> --producer-image-sha256 <pin> --producer-source-snapshot-sha256 <pin> [--expected <absolute-json> --expected-sha256 <pin>]
                      parity-reset, reset-stale-fetch, store-stall, early-low-response, early-high-response, reset-before-store and reset-after-store require both expectation options. Other profiles support export inspection without parity coverage.
                  pipeline reopen-cpu-step-parity <inspect-cpu-step-circt inputs including --expected and its pin> --host-profile <absolute-json> --host-profile-sha256 <pin> --receipt <absolute-json> --receipt-sha256 <pin> [--memory-observation <absolute-json> --memory-observation-sha256 <pin>]
                      Both RAM readers accept the preview-cpu-step profiles below. Log accepted requests only, never injected response bytes.
                      Add --native-memory-observation <absolute-json> --native-memory-observation-sha256 <pin>
                      to compare both RAM observations. Reopen requires live-step-circt-memory/v1 and, for the paired
                      native side, live-step-native-memory/v1. Standalone native uses live-cpu-step-memory-observation/v1.
                      Step bus profiles are listed under preview-cpu-step. Export requires Linux and the qualified firtool path pinned in the request.
                  pipeline prepare-cpu-expectations --runtime-state <absolute-json> --runtime-state-sha256 <external-pin> --step-trace <absolute-json> --step-trace-sha256 <external-pin> --artifact-pins <absolute-json> --artifact-pins-sha256 <external-pin>
                  pipeline prepare-cpu-rtl --stage-root <absolute-directory> --manifest-sha256 <external-pin> --pins <absolute-json> --pins-sha256 <external-pin> --profile start-only|first-write|all-boundaries|missing-high-response
                  pipeline inspect-cpu-runtime --stage-root <absolute-directory> --manifest-sha256 <external-pin> --pins <absolute-json> --pins-sha256 <external-pin> --runtime-state <absolute-json> --runtime-state-sha256 <external-pin> --step-trace <absolute-json> --step-trace-sha256 <external-pin> [--rtl-capture <absolute-json> --rtl-capture-sha256 <external-pin>] [--retention-report <absolute-json> --retention-report-sha256 <external-pin> [--cpu-input <absolute-json> --cpu-input-sha256 <external-pin>]] [--runtime-receipt <absolute-json> --runtime-receipt-sha256 <external-pin> --runtime-context <absolute-json> --runtime-context-sha256 <external-pin> [--retain-runtime-evidence true | --runtime-evidence-manifest-sha256 <external-pin>]]
                  pipeline retain-cpu-window --stage-root <absolute-directory> --request <absolute-json> --request-sha256 <external-pin> --cpu-input <absolute-json> --cpu-input-sha256 <external-pin> [--runtime-state <absolute-json> --runtime-state-sha256 <external-pin> --step-trace <absolute-json> --step-trace-sha256 <external-pin>]
                  pipeline preview-cpu-cma --request <absolute-json> --request-sha256 <external-pin> --cpu-input <absolute-json> --cpu-input-sha256 <external-pin>
                  pipeline preview-cpu-mixed --request <absolute-json> --request-sha256 <external-pin> --cpu-input <absolute-json> --cpu-input-sha256 <external-pin>
                  pipeline preview-cpu-window --request <absolute-json> --request-sha256 <external-pin> --cpu-input <absolute-json> --cpu-input-sha256 <external-pin> [--runtime-state <absolute-json> --runtime-state-sha256 <external-pin> --step-trace <absolute-json> --step-trace-sha256 <external-pin>]
                  pipeline preview-cpu-step --request <absolute-json> --request-sha256 <external-pin> --cpu-input <absolute-json> --cpu-input-sha256 <external-pin> [--step-bus-plan sta-nop|missing-fetch-response|unsupported-opcode|unsolicited-response|early-low-response|early-high-response|late-low-response|late-high-response|post-store-response|busy-start|parity-reset|reset-stale-fetch|store-stall|reset-before-store|reset-after-store] [--runtime-state <absolute-json> --runtime-state-sha256 <external-pin> --step-trace <absolute-json> --step-trace-sha256 <external-pin>]
                      Replay a local CPU checkpoint and report candidate retirements and calendars.
                      Reopen paired raw EXT03 observations against the retained checkpoint; CandidateOnly and no qualification.
                  pipeline qualified-candidate --request <absolute-json> --request-sha256 <external-pin> --manifest <approved-json> --approved-manifest-sha256 <external-pin> --lock <qualified-v03-or-single-json> --lock-sha256 <external-pin> --index <bridge-v2-index-json> --index-sha256 <external-pin> --closure-sha256 <external-live-pin> --csc-closure-profile <absolute-sidecar> --csc-closure-profile-sha256 <external-pin> --bridge-workspace <readonly-canonical-directory> --assembly-name <exact-csc-assembly> --binding-id <approved-id> --sessions-root <core-owned-canonical-directory> [--csc-profile <independent-roslyn-profile> --csc-profile-sha256 <external-pin>] [--bridge-v3-output-index <absolute-json> --bridge-v3-output-index-sha256 <external-pin> --bridge-v3-output-closure-sha256 <external-pin> --bridge-v3-task-output-witness <absolute-json> --bridge-v3-task-output-witness-sha256 <external-pin> --csc-captured-generated-output-profile <absolute-json> --csc-captured-generated-output-profile-sha256 <external-pin> --generated-source-order <absolute-json> --generated-source-order-sha256 <external-pin>] [--bridge-v4-output-index <absolute-json> --bridge-v4-output-index-sha256 <external-pin> --bridge-v4-output-closure-sha256 <external-pin> --bridge-v4-task-output-witness <absolute-json> --bridge-v4-task-output-witness-sha256 <external-pin> --csc-captured-compiler-output-profile <absolute-json> --csc-captured-compiler-output-profile-sha256 <external-pin> --generated-source-order <absolute-json> --generated-source-order-sha256 <external-pin>] [--timeout-seconds 120]
                      Core-only opt-in Bridge-v2 data transport -> independent Roslyn/P02 -> same candidate Coordinator. Does NOT grant native RTL proof or acceptance.
                  pipeline candidate|accepted --request <absolute-json> --golden-source <absolute-file> --corelib <absolute-file> --sessions-root <existing-owned-canonical-directory> [--timeout-seconds 120]
                      Opt-in real Coordinator; unqualified verifier/native backend remains Blocked.
                      Request JSON must omit Session and use empty VerificationWorkspace.
                  bridge audit-body-facts <absolute-policy> <external-policy-sha256> <facts> <capture> <pe> <pdb> <source>
                      Read-only independent metadata/PDB/IL corroboration, candidate-only.
                  bridge audit-csc-response --workspace <absolute-dir> --manifest <absolute-json> --manifest-sha256 <external-pin> --origin-map <absolute-json> --origin-map-sha256 <external-pin> --tool <absolute-CscResponseAudit.dll> --tool-sha256 <external-pin> --dotnet <absolute-sdk-dotnet-host> --dotnet-sha256 <external-pin> --roslyn-sha256 <external-pin> --csharp-sha256 <external-pin> --execution-manifest <absolute-json> --execution-manifest-sha256 <external-pin>
                      Launch a caller-approved, externally pinned SDK Roslyn runtime bundle for a candidate-only response preflight. Does not attest Csc execution, compare PE/PDB/generated outputs, or grant source admission.
                  bridge inspect --index <absolute-import-index> --expected-revision <40-hex> --expected-sha256 <64-hex> --expected-snapshot <64-hex>
                      Bounded sidecar/v1 software-facts import; never hardware acceptance.
                  bridge capture-csc-outputs --base-workspace <dir> --base-index <file> --base-index-sha256 <sha256> --base-closure-sha256 <sha256> --csc-profile <file> --csc-profile-sha256 <sha256> --capture-root-sha256 <sha256> --capture-index-sha256 <sha256> --manifest <file> --manifest-sha256 <sha256> --output-workspace <new-temp-dir> --output-index <new-temp-file> --output-witness <new-temp-file>
                      Capture a separately pinned Csc output supplement into a new Core-owned workspace and independently import as CandidateOnly; does not attest task execution or admission.
                  bridge produce-csc-generated-order --workspace <owned-dir> --profile <json> --profile-sha256 <external-pin> --core-index <json> --core-index-sha256 <external-pin> --core-closure-sha256 <external-pin> --driver-log <log> --driver-log-sha256 <external-pin> --pdb <portable-pdb> --pdb-sha256 <external-pin> --output <new-json>
                      Build and independently audit a CandidateOnly generated-source order manifest against captured rows and PDB; no Golden Csc execution or admission claim.
                  bridge produce-csc-output-manifest --workspace <owned-dir> --core-index <json> --core-index-sha256 <external-pin> --core-closure-sha256 <external-pin> --csc-profile <json> --csc-profile-sha256 <external-pin> --capture-index-sha256 <external-pin> --capture-root-sha256 <external-pin> --output-inventory <json> --output-inventory-sha256 <external-pin> --task-crosswalk <json> --task-crosswalk-sha256 <external-pin> --direct-comparison <json> --direct-comparison-sha256 <external-pin> --output <new-json>
                  bridge produce-csc-output-profile --workspace <owned-dir> --index <v2-index> --index-sha256 <external-pin> --closure-sha256 <external-pin> --csc-profile <json> --csc-profile-sha256 <external-pin> --capture-index-sha256 <external-pin> --capture-root-sha256 <external-pin> --generated-order <json> --generated-order-sha256 <external-pin> --output-index <v4-index> --output-index-sha256 <external-pin> --output-closure-sha256 <external-pin> --task-output-witness <json> --task-output-witness-sha256 <external-pin> --output <new-json>
                      Build a strict unqualified output manifest from pinned output bytes/crosswalk/comparison; does not attest Csc write/read provenance or admission.
                  manifest validate <path>   Strict v0.2 authoring validation + canonical SHA-256
                  candidate addword --golden-source <absolute-file> --manifest <absolute-file> --output <existing-absolute-workspace>
                      Exact pinned Golden AddWord AST projection -> validated scalar HWIR candidate only.
                      Emits immutable candidate-<sha256>.json and report-<sha256>.json; JSON stdout.
                  hwir inspect <absolute-candidate-json>    Inspect and revalidate bounded scalar candidate JSON.
                  hwir validate <absolute-candidate-json>   Recheck typed scalar semantics and canonical digest.
                  csharp-hls prepare-clocked-parity --export <json> --export-sha256 <sha> --expected <json> --expected-sha256 <sha>
                  csharp-hls reopen-clocked-parity --export <json> --export-sha256 <sha> --expected <json> --expected-sha256 <sha> --receipt <json> --receipt-sha256 <sha> --host-profile <json> --host-profile-sha256 <sha>
                  csharp-hls inspect-clocked-parity --export <json> --export-sha256 <sha> --expected <json> --expected-sha256 <sha> --native <json> --native-sha256 <sha> --circt <json> --circt-sha256 <sha> --simulator-sha256 <sha>
                  csharp-hls verify-local-hwir <absolute-hwir-json> <artifact-sha256> <canonical-sha256>
                      Revalidate a pinned canonical Local scalar candidate.
                  studio publish-addword --golden-source <absolute-file> --manifest <absolute-file> --output <existing-absolute-workspace> [--source-inventory <file> --inventory-report <file> --source-capture <file> --project-graph <file>]
                      Publish the pinned source-derived HWIR candidate; RTL and proof not run.
                  studio publish-subword --golden-source <absolute-file> --manifest <absolute-file> --output <existing-absolute-workspace> [--source-inventory <file> --inventory-report <file> --source-capture <file> --project-graph <file>]
                      Publish the pinned SubWord candidate; RTL and proof not run.
                  studio publish-working-addword --working-source <file> --git-root <dir> --manifest <file> --output <dir> --source-inventory <file> --inventory-report <file> --source-capture <file> --project-graph <file> [--dependency-index <file>]
                  studio publish-working-subword --working-source <file> --git-root <dir> --manifest <file> --output <dir> --source-inventory <file> --inventory-report <file> --source-capture <file> --project-graph <file> [--dependency-index <file>]
                  studio publish-multiplyword --golden-source <file> --manifest <file> --output <dir>
                  studio publish-working-multiplyword --working-source <file> --git-root <dir> --manifest <file> --output <dir> --source-inventory <file> --inventory-report <file> --source-capture <file> --project-graph <file> [--dependency-index <file>]
                  studio publish-working-word-dispatch --working-source <file> --enum-source <file> --git-root <dir> --manifest <file> --output <dir> --source-inventory <file> --inventory-report <file> --source-capture <file> --project-graph <file> --dependency-index <file> --msbuild-imports <file> [--candidate-run <dir>] [--include-direct true] [--include-shifts true]
                      Publish exact captured working-tree AddWord; HEAD is base context, not a clean-tree claim.
                  studio publish-scheduler-prefix --git-root <dir> --output <dir> --source-inventory <file> --inventory-report <file> --source-capture <file> --project-graph <file> --dependency-index <file> --msbuild-imports <file> [--csc-crosscheck <file>]
                      Captured scheduler call-prefix candidate; no clock/reset/stall qualification.
                  studio publish-scheduler-cycle-counter --git-root <dir> --output <dir> --source-inventory <file> --inventory-report <file> --source-capture <file> --project-graph <file> --dependency-index <file> --msbuild-imports <file> --candidate-run <dir>
                      Publish the bounded source-bound initialized counter candidate; call_clock is an abstract invocation event, with no physical-clock claim.
                  studio publish-scheduler-outer-gate-refresh --git-root <dir> --output <dir> --source-inventory <file> --inventory-report <file> --source-capture <file> --project-graph <file> --dependency-index <file> --msbuild-imports <file> --candidate-run <dir>
                      Publish the source-pinned four-attempt scheduler outer-gate candidate; StructuralOnly, no Processor equivalence.
                  studio publish-csr-access --csr-file <file> --policy-file <file> --base-commit <40-hex> --candidate-run <dir> --source-inventory <file> --captured-sources <file> --source-dependencies <file> --output <existing-dir>
                      Validate and publish the source-pinned CSR access candidate run; StructuralOnly, not Golden equivalence.
                  studio export-demo <empty-dir>  Synthetic, unverified Studio interchange bundle
                  studio publish-demo <workspace> Content-addressed synthetic Studio snapshot + live manifest
                Commands (PLANNED, NOT IMPLEMENTED):
                  binding resolve <path>
                  analyze <path>
                  elaborate <path>
                  rtl emit <path>
                  verify ladder <path>
                RTL/formal/independent verification: NotRun. Never accepted RTL.
                Candidate JSON is a bounded CLI interchange, not the general canonical HWIR serializer.
                """);
            return 0;
        }

        if (args.Length == 3 && args[0] == "manifest" && args[1] == "validate")
        {
            try
            {
                HardwareBindingsManifest manifest = new HardwareManifestLoader().Load(args[2]);
                Console.WriteLine($"schema: {manifest.SchemaVersion}");
                Console.WriteLine($"bindings: {manifest.Bindings.Count}");
                Console.WriteLine($"canonical-sha256: {HardwareManifestCodec.Sha256(manifest)}");
                Console.WriteLine("authoring-only: source identity, evidence and RTL NOT qualified");
                return 0;
            }
            catch (HardwareManifestException ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 2;
            }
        }

        if (args.Length == 3 && args[0] == "studio" && args[1] == "export-demo")
        {
            try
            {
                StudioExportBundle bundle = new StudioArtifactBundleExporter().Export(
                    StudioDemoDesign.Create(),
                    new StudioExportOptions("synthetic-scalar-demo", "Synthetic scalar addition"));
                await new StudioArtifactWriter().WriteAsync(
                    bundle, Path.GetFullPath(args[2])).ConfigureAwait(false);
                Console.WriteLine("Studio bundle written: structuralOnly; RTL/Golden verification NOT RUN.");
                return 0;
            }
            catch (Exception ex) when (ex is StudioVisualizationException
                or IOException or UnauthorizedAccessException or ArgumentException)
            {
                Console.Error.WriteLine("Studio export refused: " + ex.Message);
                return 2;
            }
        }

        if (args.Length == 3 && args[0] == "studio" && args[1] == "publish-demo")
        {
            try
            {
                StudioPublicationReceipt receipt = await new StudioSnapshotPublisher()
                    .PublishDemoAsync(Path.GetFullPath(args[2])).ConfigureAwait(false);
                Console.WriteLine("Published candidate-only Studio project: " +
                    receipt.StableManifestPath);
                Console.WriteLine("Snapshot " + receipt.SnapshotDigest +
                    " (C#→RTL/Golden equivalence NOT RUN).");
                return 0;
            }
            catch (Exception ex) when (ex is StudioVisualizationException
                or IOException or UnauthorizedAccessException or ArgumentException)
            {
                Console.Error.WriteLine("Studio snapshot publication refused: " + ex.Message);
                return 2;
            }
        }

        return CandidateCliWorkflow.Unsupported(args);
    }
}
