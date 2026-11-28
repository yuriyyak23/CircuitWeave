using System.Text.Json;
using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.GraphNavigation;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Model;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidDataException(message);
}
var loader = new StudioWorkspaceLoader();
string scratch = Path.Combine(Path.GetTempPath(), "cw-consumer-negative-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
try
{
    var missing = await loader.OpenAsync(Path.Combine(scratch, "studio.project.json"));
    Check(!missing.Success, "Missing manifest accepted.");
    await File.WriteAllTextAsync(Path.Combine(scratch, "studio.project.json"), "{invalid");
    var invalid = await loader.OpenAsync(Path.Combine(scratch, "studio.project.json"));
    Check(!invalid.Success, "Invalid manifest accepted.");
    Console.WriteLine("PASS missing/invalid manifest refusal");
    foreach (string manifest in args)
    {
        var result = await loader.OpenAsync(Path.GetFullPath(manifest));
        Check(result.Success && result.Value is not null, "Consumer rejected publication: " + result.Error);
        var session = result.Value!;
        Check(session.Graph.Trust == StudioDocumentTrust.StructuralOnly, "Consumer promoted trust.");
        Check(session.Artifacts.All(a => a.HasDeclaredDigest), "Publication lacks artifact hashes.");
        string[] expectedRuntimeStoreArtifactIds =
        [
            "runtime-store-policy-reject-receipt", "runtime-store-policy-reject-check", "runtime-store-policy-reject-trx",
            "runtime-store-stale-epoch-receipt", "runtime-store-stale-epoch-trx",
            "runtime-store-owner-atomic-receipt", "runtime-store-owner-atomic-trx",
            "runtime-store-golden-source-comparison", "runtime-store-test-source", "runtime-store-testing-overlay",
            "runtime-store-testing-patch", "runtime-store-base-fixture-manifest",
        ];
        var runtimeStoreArtifacts = session.Artifacts
            .Where(a => a.Artifact.Id.StartsWith("runtime-store-", StringComparison.Ordinal))
            .ToArray();
        if (session.Project.ProjectId == "hybridcpu-selected-store-revalidation-v1")
        {
            Check(runtimeStoreArtifacts.Select(a => a.Artifact.Id).OrderBy(id => id, StringComparer.Ordinal)
                    .SequenceEqual(expectedRuntimeStoreArtifactIds.OrderBy(id => id, StringComparer.Ordinal)),
                "Selected-store runtime evidence artifacts were omitted from the inspected Studio project.");
            foreach (var artifact in runtimeStoreArtifacts)
                Check(artifact.HasDeclaredDigest &&
                      artifact.ActualSha256.Equals(artifact.Artifact.Sha256, StringComparison.OrdinalIgnoreCase) &&
                      artifact.Artifact.ByteLength == artifact.ActualSize,
                    "Selected-store runtime artifact digest or byte length did not verify: " + artifact.Artifact.Id);
        }
        int indexedRetireTraces = session.Artifacts.Count(a => a.Artifact.Kind == StudioArtifactKind.RetireTrace);
        int loadedRetireTraces = session.RetireTraces?.Count ?? 0;
        Check(indexedRetireTraces == loadedRetireTraces,
            $"Consumer dropped retire traces: indexed={indexedRetireTraces}, loaded={loadedRetireTraces}.");
        var loadedTraceDocuments = session.RetireTraces ?? Array.Empty<CircuitWeave.Studio.Traces.StudioRetireTraceDocument>();
        foreach (var trace in loadedTraceDocuments)
            Check(trace.Events.Count > 0, "Consumer loaded an empty retire trace document.");
        var extendedRetireEvents = loadedTraceDocuments.SelectMany(t => t.Events)
            .Where(e => e.RegisterWrite?.Contains("cwstudio.retire-extended/v1", StringComparison.Ordinal) == true)
            .ToArray();
        foreach (var ev in extendedRetireEvents)
            Check(ev.MemoryEffects?.Contains("cwstudio.ordered-memory-effects/v1", StringComparison.Ordinal) == true,
                "Consumer lost ordered architectural memory effects from the v1 presentation projection.");
        // Mutate only an isolated minimal copy; the supplied publication stays untouched.
        var declaredHwir = session.Project.Artifacts.Single(a => a.Id == session.Project.DefaultGraphArtifactId);
        var hwirBytes = await File.ReadAllBytesAsync(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(manifest))!, declaredHwir.RelativePath));
        var localArtifact = declaredHwir with { RelativePath = "candidate.json" };
        var localProject = session.Project with { Artifacts = new[] { localArtifact } };
        var localPointer = Path.Combine(scratch, "studio.project.json");
        var localHwir = Path.Combine(scratch, localArtifact.RelativePath);
        await File.WriteAllBytesAsync(localHwir, hwirBytes);
        await File.WriteAllTextAsync(localPointer, JsonSerializer.Serialize(localProject, StudioJson.Options));
        Check((await loader.OpenAsync(localPointer)).Success, "Minimal negative-test baseline failed.");
        File.Delete(localHwir);
        Check(!(await loader.OpenAsync(localPointer)).Success, "Missing HWIR accepted.");
        var staleBytes = hwirBytes.ToArray();
        staleBytes[0] ^= 1;
        await File.WriteAllBytesAsync(localHwir, staleBytes);
        var stale = await loader.OpenAsync(localPointer);
        Check(!stale.Success && stale.Error?.Contains("SHA-256", StringComparison.Ordinal) == true, "Stale HWIR not refused by digest.");
        byte[] badHwir = "{invalid"u8.ToArray();
        await File.WriteAllBytesAsync(localHwir, badHwir);
        localArtifact = localArtifact with { Sha256 = Convert.ToHexString(SHA256.HashData(badHwir)).ToLowerInvariant(), ByteLength = badHwir.Length };
        await File.WriteAllTextAsync(localPointer, JsonSerializer.Serialize(localProject with { Artifacts = new[] { localArtifact } }, StudioJson.Options));
        var malformed = await loader.OpenAsync(localPointer);
        Check(!malformed.Success && malformed.Error?.Contains("HWIR import failed", StringComparison.Ordinal) == true, "Digest-matched malformed HWIR accepted.");
        var graph = GraphNavigationIndex.Create(session.Graph);
        Check(graph.NodeCount == session.Graph.Nodes.Count && graph.EdgeCount == session.Graph.Edges.Count, "Index lost graph entries.");
        var children = new HashSet<string>(StringComparer.Ordinal);
        for (int offset = 0; ; offset += 7)
        {
            var page = graph.GetChildren(session.Graph.TopModuleId, offset, 7);
            foreach (var node in page.Items)
            {
                Check(children.Add(node.Id), "Pagination duplicated child.");
                Check(graph.GetPath(node.Id).Contains(session.Graph.TopModuleId), "Child lost owner path.");
            }
            if (!page.HasMore) { Check(children.Count == page.TotalCount, "Pagination lost child."); break; }
        }
        int excerpts = 0;
        if (session.SourceMap is { } map)
            excerpts = map.Mappings.Count(m => CapturedNodeSource.Excerpt(session, m.Source) is not null);
        int sourceCount = session.SourceInventory?.Symbols.Count ?? 0;
        if (session.Project.ProjectId.StartsWith("csharp-hls-", StringComparison.Ordinal))
        {
            Check(session.SourceInventory is not null && sourceCount > 0 &&
                  (session.SourceInventory.CapturedSourceFiles?.Count ?? 0) > 0 &&
                  (session.CapturedSourceTexts?.Count ?? 0) > 0,
                "C# HLS publications must expose their captured source inventory and bytes through the current Studio loader.");
        }
        bool translationFaultSourceTransition = false;
        bool packetOwnerSourceTransition = false;
        bool memoryConflictSourceTransition = false;
        bool memoryConflictSourceSearch = false;
        bool storeAdmissionSourceTransition = false;
        bool storeAdmissionSourceSearch = false;
        bool legacyDeferredStorePrevalidationSourceSearch = false;
        bool legacyDeferredStorePrevalidationSourceTransition = false;
        int legacyDeferredStorePrevalidationMappings = 0;
        bool selectedStoreRevalidationSourceSearch = false;
        bool selectedStoreRevalidationSourceTransition = false;
        int selectedStoreRevalidationMappings = 0;
        bool sharedScalarReadSourceSearch = false;
        bool sharedScalarReadSourceTransition = false;
        int sharedScalarReadMappings = 0;
        bool packetOwnerSourceSearch = false;
        int packetOwnerMappings = 0;
        int storeAdmissionMappings = 0;
        int translationFaultDerivedOutputsMapped = 0;
        if (session.SourceInventory is { } inventory)
        {
            int expectedCapturedTextCount = (inventory.CapturedSourceFiles?.Count ?? 0) + (inventory.GeneratedSourceFiles?.Count ?? 0);
            Check(session.CapturedSourceTexts?.Count == expectedCapturedTextCount,
                $"Studio did not load every captured project/generated source: expected={expectedCapturedTextCount}, actual={session.CapturedSourceTexts?.Count ?? 0}.");
            // This assertion belongs to the fixed HybridCPU release fixture only.
            // Generic C# HLS publications carry their own captured types/sources.
            if (!session.Project.ProjectId.StartsWith("csharp-hls-", StringComparison.Ordinal))
            {
                var dependencyProjectType = inventory.Symbols.SingleOrDefault(s => s.Symbol == "global::HybridCPU.ManagedRuntime.HybridCpuManagedActiveAllocationV1");
                Check(dependencyProjectType is not null && dependencyProjectType.Declarations.Count > 0,
                    "Release dependency-project symbol is absent from source inventory.");
                string dependencySourcePath = dependencyProjectType!.Declarations[0].File;
                Check(session.CapturedSourceTexts!.TryGetValue(dependencySourcePath, out string? dependencySourceText) &&
                      dependencySourceText.Contains("HybridCpuManagedActiveAllocationV1", StringComparison.Ordinal),
                    "Release dependency-project captured source bytes cannot be retrieved.");
            }
            var all = SourceInventorySearch.Find(inventory.Symbols, "");
            Check(all.Count == sourceCount, "Source search lost symbols.");
            bool consumedSlotCandidate = session.Project.ProjectId == "hybridcpu-consumed-decoded-bundle-slots-v1";
            bool trapEntryCandidate = session.Project.ProjectId == "hybridcpu-trap-entry-retire";
            bool pageFaultMetadataCandidate = session.Project.ProjectId == "hybridcpu-pagefault-delivery-composed";
            bool memoryConflictCandidate = session.Project.ProjectId == "hybridcpu-coarse-memory-conflict-classifier-v1";
            bool storeAdmissionCandidate = session.Project.ProjectId == "hybridcpu-single-lane-scalar-store-admission-v1";
            bool legacyDeferredStorePrevalidationCandidate = session.Project.ProjectId == "hybridcpu-legacy-deferred-store-prevalidation-v1";
            bool selectedStoreRevalidationCandidate = session.Project.ProjectId == "hybridcpu-selected-store-revalidation-v1";
            bool sharedScalarReadCandidate = session.Project.ProjectId == "hybridcpu-shared-scalar-read-fifo-v1";
            var consumedSearch = consumedSlotCandidate
                ? SourceInventorySearch.Find(inventory.Symbols, "ResolveConsumedDecodedBundleSlotMask")
                : Array.Empty<SourceInventorySearch.Match>();
            if (consumedSlotCandidate)
                Check(consumedSearch.Any(m => m.MatchingMembers > 0), "Consumed-slot Processor member is not searchable in captured inventory.");
            var memoryConflictSearch = memoryConflictCandidate
                ? SourceInventorySearch.Find(inventory.Symbols, "HasCoarseMemoryConflict")
                : Array.Empty<SourceInventorySearch.Match>();
            memoryConflictSourceSearch = memoryConflictSearch.Any(m => m.MatchingMembers > 0);
            if (memoryConflictCandidate)
                Check(memoryConflictSearch.Any(m => m.MatchingMembers > 0 && m.Symbol.Symbol.EndsWith("YAKSys_Hybrid_CPU.Core.Legality.BundleLegalityAnalyzer", StringComparison.Ordinal)),
                    "Coarse memory conflict method is not searchable in captured inventory.");
            var storeAdmissionSearch = storeAdmissionCandidate
                ? SourceInventorySearch.Find(inventory.Symbols, "TryAcceptScalarStore")
                : Array.Empty<SourceInventorySearch.Match>();
            storeAdmissionSourceSearch = storeAdmissionSearch.Any(m => m.MatchingMembers > 0);
            if (storeAdmissionCandidate)
                Check(storeAdmissionSearch.Any(m => m.MatchingMembers > 0 && m.Symbol.Symbol.EndsWith("HybridCPU_ISE.CloseToHSL.Memory.Timing.MemoryCycleController", StringComparison.Ordinal)),
                    "Single-lane store admission method is not searchable in captured inventory.");
            var trapEntrySearch = trapEntryCandidate
                ? SourceInventorySearch.Find(inventory.Symbols, "CreatePipelineEvent")
                : Array.Empty<SourceInventorySearch.Match>();
            if (trapEntryCandidate)
                Check(trapEntrySearch.Any(m => m.Symbol.Symbol.Contains("TrapMicroOp", StringComparison.Ordinal) && m.MatchingMembers > 0),
                    "TrapMicroOp event-construction member is not searchable in captured inventory.");
            var translationFaultSearch = pageFaultMetadataCandidate
                ? SourceInventorySearch.Find(inventory.Symbols, "CpuInstructionTranslationFault")
                : Array.Empty<SourceInventorySearch.Match>();
            if (pageFaultMetadataCandidate)
                Check(translationFaultSearch.Any(m => m.Symbol.Symbol.EndsWith(".CpuInstructionTranslationFault", StringComparison.Ordinal) && m.MatchingMembers > 0),
                    "CpuInstructionTranslationFault type is not searchable in captured inventory.");
            foreach (var processor in inventory.Symbols.Where(s => s.Symbol.EndsWith("YAKSys_Hybrid_CPU.Processor", StringComparison.Ordinal)))
            {
                Check(SourceInventorySearch.Find(inventory.Symbols, processor.Symbol).Any(m => m.Symbol == processor), "Processor selection failed.");
                Check(processor.Declarations.Count > 0, "Processor partial locations missing.");
                Check(processor.Declarations.SelectMany(d => d.MemberIds ?? Array.Empty<string>()).All(id => processor.Members?.Any(m => m.Id == id) == true), "Partial member identity missing.");
            }
            if (session.Project.ProjectId == "hybridcpu-packet-owner-partial-grant")
            {
                const string symbol = "YAKSys_Hybrid_CPU.Processor.CPU_Core.TryPreparePacketOwnerScalarIssue";
                var search = SourceInventorySearch.Find(inventory.Symbols, "TryPreparePacketOwnerScalarIssue");
                packetOwnerSourceSearch = search.Any(match => match.MatchingMembers > 0 && match.Symbol.Symbol.EndsWith("YAKSys_Hybrid_CPU.Processor.CPU_Core", StringComparison.Ordinal));
                Check(packetOwnerSourceSearch, "Packet-owner source member is not searchable in captured Release inventory.");
                var mapped = session.SourceMap?.Mappings.Where(m => m.Source.Symbol == symbol &&
                    m.Source.RelativePath.EndsWith("CPU_Core.PacketOwnerIssue.cs", StringComparison.Ordinal)).ToArray()
                    ?? Array.Empty<StudioImportedSourceMapping>();
                packetOwnerMappings = mapped.Length;
                Check(mapped.Length > 0, "Packet-owner caller has no source-map entry.");
                Check(mapped.Any(m => graph.GetPath(m.GraphNodeId).Contains(session.Graph.TopModuleId)),
                    "Packet-owner graph node cannot be selected in its hierarchy.");
                Check(mapped.Any(m => m.Source.Repository.StartsWith("urn:circuitweave:dirty-source-capture:sha256:", StringComparison.Ordinal) &&
                    m.Source.Commit.Length == 40 && CapturedNodeSource.Excerpt(session, m.Source)?.Contains("TryPreparePacketOwnerScalarIssue", StringComparison.Ordinal) == true),
                    "Packet-owner source-map entry does not resolve to its exact captured source excerpt.");
                packetOwnerSourceTransition = true;
            }
            if (memoryConflictCandidate && session.SourceMap is { } memoryConflictMap)
            {
                const string symbol = "YAKSys_Hybrid_CPU.Core.Legality.BundleLegalityAnalyzer.HasCoarseMemoryConflict";
                var mapped = memoryConflictMap.Mappings.Where(m => m.Source.Symbol == symbol &&
                    m.Source.RelativePath.EndsWith("BundleLegalityAnalyzer.cs", StringComparison.Ordinal)).ToArray();
                Check(mapped.Length > 0, "Coarse-memory-conflict HWIR node has no source-map entry.");
                Check(mapped.Any(m => graph.GetPath(m.GraphNodeId).Contains(session.Graph.TopModuleId)),
                    "Coarse-memory-conflict source node is not addressable under the module hierarchy.");
                Check(mapped.Any(m => m.Source.Repository.StartsWith("urn:circuitweave:dirty-source-capture:sha256:", StringComparison.Ordinal) &&
                    m.Source.Commit.Length == 40 && CapturedNodeSource.Excerpt(session, m.Source)?.Contains("HasCoarseMemoryConflict", StringComparison.Ordinal) == true),
                    "Coarse-memory-conflict source map does not transition to exact captured source text.");
                memoryConflictSourceTransition = true;
            }
            if (storeAdmissionCandidate && session.SourceMap is { } storeAdmissionMap)
            {
                const string symbol = "HybridCPU_ISE.CloseToHSL.Memory.Timing.MemoryCycleController.TryAcceptScalarStore";
                var mapped = storeAdmissionMap.Mappings.Where(m => m.Source.Symbol == symbol &&
                    m.Source.RelativePath.EndsWith("MemoryCycleController.cs", StringComparison.Ordinal)).ToArray();
                storeAdmissionMappings = mapped.Length;
                Check(mapped.Length > 0, "Single-lane store admission HWIR node has no source-map entry.");
                Check(mapped.Any(m => graph.GetPath(m.GraphNodeId).Contains(session.Graph.TopModuleId)),
                    "Single-lane store admission source node is not addressable under the module hierarchy.");
                Check(mapped.Any(m => m.Source.Repository.StartsWith("urn:circuitweave:dirty-source-capture:sha256:", StringComparison.Ordinal) &&
                    m.Source.Commit.Length == 40 && CapturedNodeSource.Excerpt(session, m.Source)?.Contains("TryAcceptScalarStore", StringComparison.Ordinal) == true),
                    "Single-lane store admission source map does not transition to exact captured source text.");
                storeAdmissionSourceTransition = true;
            }
            if (legacyDeferredStorePrevalidationCandidate && session.SourceMap is { } legacyStoreMap)
            {
                const string symbol = "YAKSys_Hybrid_CPU.Processor.CPU_Core.PrevalidateDeferredStoreEffect";
                var search = SourceInventorySearch.Find(inventory.Symbols, "PrevalidateDeferredStoreEffect");
                legacyDeferredStorePrevalidationSourceSearch = search.Any(match => match.MatchingMembers > 0 &&
                    match.Symbol.Symbol == "global::YAKSys_Hybrid_CPU.Processor.CPU_Core");
                Check(legacyDeferredStorePrevalidationSourceSearch,
                    "Legacy deferred-store prevalidation member is not searchable in captured Release inventory.");
                var mapped = legacyStoreMap.Mappings.Where(m => m.Source.Symbol == symbol &&
                    m.Source.RelativePath.EndsWith("CPU_Core.PipelineExecution.Retire.cs", StringComparison.Ordinal)).ToArray();
                legacyDeferredStorePrevalidationMappings = mapped.Length;
                Check(mapped.Length > 0, "Legacy deferred-store prevalidation HWIR has no mapped source row.");
                Check(mapped.Any(m => graph.GetPath(m.GraphNodeId).Contains(session.Graph.TopModuleId)),
                    "Legacy deferred-store prevalidation source row has no hierarchy path.");
                Check(mapped.Any(m => m.Source.Repository.StartsWith("urn:circuitweave:dirty-source-capture:sha256:", StringComparison.Ordinal) &&
                    m.Source.Commit.Length == 40 && CapturedNodeSource.Excerpt(session, m.Source)?.Contains("PrevalidateDeferredStoreEffect", StringComparison.Ordinal) == true),
                    "Legacy deferred-store source map does not transition to the exact captured method excerpt.");
                legacyDeferredStorePrevalidationSourceTransition = true;
            }
            if (selectedStoreRevalidationCandidate && session.SourceMap is { } selectedStoreMap)
            {
                const string symbol = "YAKSys_Hybrid_CPU.Processor.CPU_Core.RequireCurrentSelectedStoreLayout";
                var search = SourceInventorySearch.Find(inventory.Symbols, "RequireCurrentSelectedStoreLayout");
                selectedStoreRevalidationSourceSearch = search.Any(match => match.MatchingMembers > 0 &&
                    match.Symbol.Symbol == "global::YAKSys_Hybrid_CPU.Processor.CPU_Core");
                Check(selectedStoreRevalidationSourceSearch,
                    "Selected-store revalidation member is not searchable in captured Release inventory.");
                var mapped = selectedStoreMap.Mappings.Where(m => m.Source.Symbol == symbol &&
                    m.Source.RelativePath.EndsWith("CPU_Core.PipelineExecution.Memory.cs", StringComparison.Ordinal)).ToArray();
                selectedStoreRevalidationMappings = mapped.Length;
                Check(mapped.Length > 0, "Selected-store revalidation HWIR has no mapped source row.");
                Check(mapped.Any(m => graph.GetPath(m.GraphNodeId).Contains(session.Graph.TopModuleId)),
                    "Selected-store revalidation source row has no hierarchy path.");
                Check(mapped.Any(m => m.Source.Repository ==
                        "urn:circuitweave:dirty-source-capture:sha256:4b62e108e296c6a6733daa0292079e2ca18581a816888f80562c63ec65d0b1db" &&
                    m.Source.Commit.Length == 40 &&
                    CapturedNodeSource.Excerpt(session, m.Source)?.Contains("RequireCurrentSelectedStoreLayout", StringComparison.Ordinal) == true),
                    "Selected-store source map does not transition to the exact captured active method excerpt.");
                selectedStoreRevalidationSourceTransition = true;
            }
            if (sharedScalarReadCandidate)
            {
                var search = SourceInventorySearch.Find(inventory.Symbols, "TryAcceptSingleLaneScalarLoad");
                sharedScalarReadSourceSearch = search.Any(match => match.MatchingMembers > 0 &&
                    match.Symbol.Symbol.EndsWith("HybridCPU_ISE.CloseToHSL.Memory.Timing.MemoryCycleController", StringComparison.Ordinal));
                Check(sharedScalarReadSourceSearch, "Shared scalar-read ingress is not searchable in captured Release inventory.");
                var requiredIds = new[] { "shared-scalar-read-hwir", "shared-scalar-read-candidate", "shared-scalar-controller-source",
                    "shared-scalar-binding-source", "captured-release-inventory", "captured-release-sources", "captured-release-dependencies" };
                foreach (string id in requiredIds)
                {
                    var artifact = session.Artifacts.SingleOrDefault(a => a.Artifact.Id == id);
                    Check(artifact is not null && artifact.HasDeclaredDigest &&
                        artifact.ActualSha256.Equals(artifact.Artifact.Sha256, StringComparison.OrdinalIgnoreCase) &&
                        artifact.Artifact.ByteLength == artifact.ActualSize,
                        "Shared scalar-read publication artifact was not byte-verified: " + id);
                }
            }
            if (sharedScalarReadCandidate && session.SourceMap is { } sharedReadMap)
            {
                const string symbol = "HybridCPU_ISE.CloseToHSL.Memory.Timing.MemoryCycleController.TryAcceptRead";
                var mapped = sharedReadMap.Mappings.Where(m => m.Source.Symbol == symbol &&
                    m.Source.RelativePath.EndsWith("MemoryCycleController.cs", StringComparison.Ordinal)).ToArray();
                sharedScalarReadMappings = mapped.Length;
                Check(mapped.Length > 0, "Shared scalar-read HWIR has no controller source-map entries.");
                Check(mapped.Any(m => graph.GetPath(m.GraphNodeId).Contains(session.Graph.TopModuleId)),
                    "Shared scalar-read source-map entry has no hierarchy path.");
                Check(mapped.Any(m => m.Source.Repository ==
                        "urn:circuitweave:dirty-source-capture:sha256:6d7a0d7b72f2594701dd49bedb6a5a6d0eb500ea19091d1024c1d98cb556d551" &&
                    CapturedNodeSource.Excerpt(session, m.Source)?.Contains("TryAcceptRead", StringComparison.Ordinal) == true),
                    "Shared scalar-read source map does not transition to exact captured controller bytes.");
                sharedScalarReadSourceTransition = true;
            }
            if (session.CapturedSourceTexts is { Count: > 0 } && session.SourceMap?.Mappings.Any(m => m.Source.Symbol is not null) == true)
                Check(excerpts > 0, "No mapped captured source can be selected.");
            if (session.SourceMap is { } sourceMap && consumedSearch.Any())
            {
                const string consumedSymbol = "YAKSys_Hybrid_CPU.Processor.CPU_Core.ResolveConsumedDecodedBundleSlotMask";
                var mapped = sourceMap.Mappings.Where(m => m.Source.Symbol == consumedSymbol).ToArray();
                Check(mapped.Length > 0, "Consumed-slot source member has no graph/source-map entry.");
                Check(mapped.Any(m => graph.GetPath(m.GraphNodeId).Any()), "Consumed-slot graph selection has no hierarchy path.");
                Check(mapped.Any(m => CapturedNodeSource.Excerpt(session, m.Source)?.Contains("ResolveConsumedDecodedBundleSlotMask", StringComparison.Ordinal) == true),
                    "Consumed-slot graph selection cannot transition to its captured source excerpt.");
            }
            if (session.SourceMap is { } trapSourceMap && trapEntrySearch.Any())
            {
                const string trapEventSymbol = "YAKSys_Hybrid_CPU.Core.TrapMicroOp.CreatePipelineEvent";
                var mapped = trapSourceMap.Mappings.Where(m => m.Source.Symbol == trapEventSymbol).ToArray();
                Check(mapped.Length > 0, "TrapMicroOp event-construction member has no graph/source-map entry.");
                Check(mapped.Any(m => graph.GetPath(m.GraphNodeId).Any()), "Trap event source selection has no hierarchy path.");
                Check(mapped.Any(m => CapturedNodeSource.Excerpt(session, m.Source)?.Contains("TrapEntryEvent", StringComparison.Ordinal) == true),
                    "Trap event graph selection cannot transition to its captured source excerpt.");
            }
            if (pageFaultMetadataCandidate && session.SourceMap is { } faultSourceMap)
            {
                string[] flattenedFields = ["reason", "scope_domain_id", "scope_context_id", "scope_virtual_thread_id",
                    "access_kind", "virtual_address", "access_size", "operation_attempt_id", "operation_event_id",
                    "memory_operation_id", "owner_epoch", "qualification", "auxiliary", "fault_stage",
                    "has_guest_physical_address", "guest_physical_address", "memory_domain_owner_epoch",
                    "address_space_generation", "address_space_identity", "failure_offset", "translation_generation",
                    "has_request_start_guest_physical_address", "request_start_guest_physical_address"];
                foreach (string field in flattenedFields)
                {
                    var mapped = faultSourceMap.Mappings.Where(m =>
                        m.GraphNodeId == "port:processor_pagefault_delivery_top:winner_cpu_translation_fault_" + field &&
                        m.Source.RelativePath.EndsWith("CpuInstructionTranslationContour.cs", StringComparison.Ordinal)).ToArray();
                    Check(mapped.Length == 1, "Flattened translation-fault winner port is not mapped uniquely to its declaration source: " + field);
                    Check(graph.GetPath(mapped[0].GraphNodeId).Any(), "Translation-fault graph selection has no hierarchy path: " + field);
                    Check(CapturedNodeSource.Excerpt(session, mapped[0].Source)?.Contains("CpuInstructionTranslation", StringComparison.Ordinal) == true,
                        "Translation-fault graph selection cannot transition to the captured declaration source: " + field);
                }
                string[] derivedFields = ["is_valid", "failing_virtual_address_wrapped_sum", "failing_virtual_address_overflow"];
                foreach (string field in derivedFields)
                {
                    var mapped = faultSourceMap.Mappings.Where(m =>
                        m.GraphNodeId == "port:processor_pagefault_delivery_top:winner_cpu_translation_fault_" + field &&
                        m.Source.RelativePath.EndsWith("CpuInstructionTranslationContour.cs", StringComparison.Ordinal)).ToArray();
                    Check(mapped.Length == 1, "Derived translation-fault output is not mapped uniquely to source: " + field);
                    Check(graph.GetPath(mapped[0].GraphNodeId).Any(), "Derived translation-fault graph selection has no hierarchy path: " + field);
                    Check(mapped[0].Source.Symbol?.EndsWith(".CpuInstructionTranslationFault.#ctor", StringComparison.Ordinal) == true &&
                          CapturedNodeSource.Excerpt(session, mapped[0].Source)?.Contains("CpuInstructionTranslationFault", StringComparison.Ordinal) == true,
                        "Derived translation-fault output is not explicitly mapped to its containing source declaration: " + field);
                }
                translationFaultDerivedOutputsMapped = derivedFields.Length;
                translationFaultSourceTransition = flattenedFields.Length == 23;
            }
        }
        Console.WriteLine(JsonSerializer.Serialize(new { status="PASS", manifest=Path.GetFullPath(manifest), modules=session.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module), instances=session.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Instance), nodes=graph.NodeCount, edges=graph.EdgeCount, sourceSymbols=sourceCount, capturedSourceFiles=session.SourceInventory?.CapturedSourceFiles?.Count ?? 0, generatedSourceFiles=session.SourceInventory?.GeneratedSourceFiles?.Count ?? 0, loadedCapturedSourceTexts=session.CapturedSourceTexts?.Count ?? 0, capturedExcerpts=excerpts, loadedArtifactCount=session.Artifacts.Count, runtimeStoreEvidenceArtifacts=runtimeStoreArtifacts.Length, runtimeStoreEvidenceIds=runtimeStoreArtifacts.Select(a => a.Artifact.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray(), packetOwnerSourceSearch, packetOwnerSourceTransition, packetOwnerMappings, memoryConflictSourceSearch, memoryConflictSourceTransition, storeAdmissionSourceSearch, storeAdmissionSourceTransition, storeAdmissionMappings, legacyDeferredStorePrevalidationSourceSearch, legacyDeferredStorePrevalidationSourceTransition, legacyDeferredStorePrevalidationMappings, selectedStoreRevalidationSourceSearch, selectedStoreRevalidationSourceTransition, selectedStoreRevalidationMappings, sharedScalarReadSourceSearch, sharedScalarReadSourceTransition, sharedScalarReadMappings, translationFaultSourceTransition, translationFaultSourceFieldsChecked=translationFaultSourceTransition ? 23 : 0, translationFaultDerivedOutputsMappedToContainingType=translationFaultDerivedOutputsMapped, translationFaultDerivedExpressionTransition="BLOCKED: read-only Studio CapturedNodeSource resolves only M:<symbol>(...) method locations; property getter inventory IDs omit the opening parameter signature and cannot resolve IsValid/FailingVirtualAddress source lines.", retireTraceDocuments=loadedRetireTraces, retireTraceEvents=loadedTraceDocuments.Sum(t => t.Events.Count), extendedRetireEvents=extendedRetireEvents.Length, trust="StructuralOnly", negativeChecks=new[] { "missing-hwir", "stale-hwir-sha256", "digest-matched-invalid-hwir" }, scope="current Studio source APIs; no interactive UI or hardware equivalence" }));
    }
}
finally { Directory.Delete(scratch, true); }

