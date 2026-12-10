using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CscRuntimeBindingClosureDiagnosticV1Fixtures
{
    private const string RootId = "Fixture.Root,Version=1.0.0.0,Culture=neutral,PublicKeyToken=aaaaaaaaaaaaaaaa";
    private const string DepId = "Fixture.Dependency,Version=2.0.0.0,Culture=neutral,PublicKeyToken=bbbbbbbbbbbbbbbb";
    private const string RootContext = "FixtureAnalyzerLoadContext #1";
    private const string DepPath = "C:\\fixture\\dependency.dll";
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    public static void Run()
    {
        RunManifestSchemaCompatibilityIsExplicit();
        ResolutionAttemptResultsUseClrEtwNumericContract();
        SuccessfulStopCorrelatesPriorFailedResolutionStageByActivityId();
        FailedResolutionWithoutActivityJoinRemainsIncomplete();
        SuccessfulExactGraphPreservesContextDomains();
        RootContextCanBeAttributedFromUniqueSuccessfulBind();
        RootContextWithoutUniqueSuccessfulBindRemainsGap();
        StaticReferenceWithoutObservedBindRemainsPotential();
        SuccessfulUnjoinableStopRemainsIncomplete();
        FailedUnattributedStopRemainsIncomplete();
        SuccessfulEventCountExcludesUnjoinedRows();
        MissingRequesterIsIncomplete();
        AmbiguousResultContextIsIncomplete();
        WrongBytesAreIncomplete();
        FailedReachableBindIsIncomplete();
        RequesterContextMismatchIsIncomplete();
        TruncatedEventsAreIncomplete();
        UnexpectedPayloadFieldIsRejected();
    }

    private static void RunManifestSchemaCompatibilityIsExplicit()
    {
        const string v5 = "circuitweave.8080-captured-run/v5";
        const string v6 = "circuitweave.8080-captured-run/v6";
        const string v7 = "circuitweave.8080-captured-run/v7";
        Require(CSharpHlsRuntimeBindingClosureCommand.SupportsRunManifestSchema("runtime-binding-closure", v5) &&
                !CSharpHlsRuntimeBindingClosureCommand.SupportsRunManifestSchema("runtime-binding-closure", v6) &&
                !CSharpHlsRuntimeBindingClosureCommand.SupportsRunManifestSchema("runtime-binding-closure", v7),
            "The v1 closure reader must stay pinned to v5 and refuse v6/v7.");
        Require(CSharpHlsTargetResolvedAnalyzerInventoryV1Command.SupportsRunManifestSchema("resolve-target-analyzers", v5) &&
                CSharpHlsTargetResolvedAnalyzerInventoryV1Command.SupportsRunManifestSchema("resolve-target-analyzers-v2", v6) &&
                !CSharpHlsTargetResolvedAnalyzerInventoryV1Command.SupportsRunManifestSchema("resolve-target-analyzers-v2", v5) &&
                !CSharpHlsTargetResolvedAnalyzerInventoryV1Command.SupportsRunManifestSchema("resolve-target-analyzers", v7) &&
                !CSharpHlsTargetResolvedAnalyzerInventoryV1Command.SupportsRunManifestSchema("resolve-target-analyzers-v2", v7),
            "The v1/v2 target resolver routes keep v5/v6 boundaries and refuse v7.");
        Require(CSharpHlsTargetResolvedAnalyzerInventoryV1Command.SupportsRunManifestSchema("resolve-target-analyzers-v3", v7) &&
                !CSharpHlsTargetResolvedAnalyzerInventoryV1Command.SupportsRunManifestSchema("resolve-target-analyzers-v3", v6) &&
                !CSharpHlsTargetResolvedAnalyzerInventoryV1Command.SupportsRunManifestSchema("resolve-target-analyzers-v3", v5),
            "The v3 target resolver must read v7 and refuse v5/v6.");
        Require(CSharpHlsAnalyzerPeRoleClassificationCommand.SupportsRunManifestSchema("classify-analyzer-roles", v5) &&
                CSharpHlsAnalyzerPeRoleClassificationCommand.SupportsRunManifestSchema("classify-analyzer-roles-v2", v6) &&
                !CSharpHlsAnalyzerPeRoleClassificationCommand.SupportsRunManifestSchema("classify-analyzer-roles-v2", v5) &&
                !CSharpHlsAnalyzerPeRoleClassificationCommand.SupportsRunManifestSchema("classify-analyzer-roles", v7) &&
                !CSharpHlsAnalyzerPeRoleClassificationCommand.SupportsRunManifestSchema("classify-analyzer-roles-v2", v7),
            "The v1/v2 role routes keep v5/v6 boundaries and refuse v7.");
        Require(CSharpHlsAnalyzerPeRoleClassificationCommand.SupportsRunManifestSchema("classify-analyzer-roles-v3", v7) &&
                !CSharpHlsAnalyzerPeRoleClassificationCommand.SupportsRunManifestSchema("classify-analyzer-roles-v3", v6) &&
                !CSharpHlsAnalyzerPeRoleClassificationCommand.SupportsRunManifestSchema("classify-analyzer-roles-v3", v5),
            "The v3 role reader must read v7 and refuse v5/v6.");
        Require(CSharpHlsRuntimeBindingClosureCommand.SupportsRunManifestSchema("runtime-binding-closure-v2", v6) &&
                !CSharpHlsRuntimeBindingClosureCommand.SupportsRunManifestSchema("runtime-binding-closure-v2", v5) &&
                !CSharpHlsRuntimeBindingClosureCommand.SupportsRunManifestSchema("runtime-binding-closure-v2", v7),
            "The v2 closure reader must read v6 and refuse v5/v7.");
        Require(CSharpHlsRuntimeBindingClosureCommand.SupportsRunManifestSchema("runtime-binding-closure-v3", v7) &&
                !CSharpHlsRuntimeBindingClosureCommand.SupportsRunManifestSchema("runtime-binding-closure-v3", v6) &&
                !CSharpHlsRuntimeBindingClosureCommand.SupportsRunManifestSchema("runtime-binding-closure-v3", v5),
            "The v3 closure reader must read v7 and refuse v5/v6.");
        foreach (string unsupported in new[] { "circuitweave.8080-captured-run/v4", "circuitweave.8080-captured-run/v7", "" })
            Require(!CSharpHlsRuntimeBindingClosureCommand.SupportsRunManifestSchema("runtime-binding-closure-v2", unsupported) &&
                    !CSharpHlsTargetResolvedAnalyzerInventoryV1Command.SupportsRunManifestSchema("resolve-target-analyzers-v2", unsupported) &&
                    !CSharpHlsAnalyzerPeRoleClassificationCommand.SupportsRunManifestSchema("classify-analyzer-roles-v2", unsupported),
                "Unknown captured-run schema must refuse: " + unsupported);
    }

    private static void SuccessfulStopCorrelatesPriorFailedResolutionStageByActivityId()
    {
        const string activityId = "4a0f4e62-bf07-4c41-93c0-7de1a531f76d";
        CSharpHlsRuntimeBindingEvent[] events =
        [
            new(0, 290, "AssemblyLoadStart", RootId, RootContext, DepId, "BinderResultContext", false, "", "", activityId),
            new(1, 292, "ResolutionAttempted", "", "", DepId, "BinderResultContext", false, "", "", activityId),
            Event(2, RootId, RootContext, DepId, "BinderResultContext", true, DepId, DepPath) with { ActivityId = activityId }
        ];
        CSharpHlsRuntimeBindingClosureResult result = Analyze(events, [Loaded(DepId, DepPath, "Default")]);
        Require(result.Status == "ObservedGraphComplete" && result.ClosureComplete,
            "A failed resolution stage inside an exact successful activity was treated as a failed assembly bind.");
        Require(result.Events.Single(x => x.EventIndex == 1).Status == "FailedResolutionStageBeforeSuccessfulStop",
            "The failed stage was not retained with its activity-scoped diagnostic classification.");
    }

    private static void FailedResolutionWithoutActivityJoinRemainsIncomplete()
    {
        CSharpHlsRuntimeBindingEvent[] events =
        [
            new(0, 290, "AssemblyLoadStart", RootId, RootContext, DepId, "BinderResultContext", false, "", ""),
            new(1, 292, "ResolutionAttempted", "", "", DepId, "BinderResultContext", false, "", ""),
            Event(2, RootId, RootContext, DepId, "BinderResultContext", true, DepId, DepPath)
        ];
        CSharpHlsRuntimeBindingClosureResult result = Analyze(events, [Loaded(DepId, DepPath, "Default")]);
        Require(!result.ClosureComplete && Has(result, "FailedReachableResolutionProbe"),
            "An uncorrelated failed resolution stage was allowed to disappear from closure gaps.");
    }

    private static void ResolutionAttemptResultsUseClrEtwNumericContract()
    {
        Require(CSharpHlsRuntimeBindingClosureDiagnosticV1.IsSuccessfulResolutionAttempt("0"),
            "CLR ResolutionAttempted Result=0 must mean success.");
        foreach (string result in new[] { "1", "2", "3", "4", "5" })
            Require(!CSharpHlsRuntimeBindingClosureDiagnosticV1.IsSuccessfulResolutionAttempt(result),
                "CLR ResolutionAttempted Result=" + result + " must remain a failed stage.");
        try
        {
            _ = CSharpHlsRuntimeBindingClosureDiagnosticV1.IsSuccessfulResolutionAttempt("6");
            throw new InvalidOperationException("Out-of-range CLR ResolutionAttempted result was accepted.");
        }
        catch (InvalidDataException) { }
    }

    private static void SuccessfulExactGraphPreservesContextDomains()
    {
        CSharpHlsRuntimeBindingClosureResult result = Analyze(
            [Event(0, RootId, RootContext, DepId, "BinderResultContext", true, DepId, DepPath),
             Event(1, RootId, RootContext, DepId, "BinderResultContext", true, DepId, DepPath)],
            [Loaded(DepId, DepPath, "ResultImageDefaultContext")]);
        Require(result.Status == "ObservedGraphComplete" && result.ClosureComplete, "Exact mini-graph did not close.");
        Require(result.JoinedEdgeCount == 1 && result.Edges[0].SuccessfulEventCount == 2, "Identical repeated binds were not deduplicated and retained.");
        Require(result.Edges[0].RequesterImageLoadContext == RootContext && result.Edges[0].RequesterEventLoadContext == RootContext,
            "Requester image/event context was not retained.");
        Require(result.Edges[0].EventResultLoadContext == "BinderResultContext" && result.Edges[0].ResolvedImageLoadContext == "ResultImageDefaultContext",
            "Binder result context was conflated with loaded image ALC.");
        Require(result.Edges[0].RequestedIdentity == DepId && result.Edges[0].MetadataReferenceIdentity == DepId &&
            result.Edges[0].ResolvedIdentity == DepId && result.Edges[0].ResolvedImageIdentity == DepId &&
            result.Edges[0].ResolvedPath == DepPath && result.Edges[0].ResolvedImagePath == DepPath,
            "Observed raw bind values and independently joined metadata/image values were not preserved.");
        Require(!result.Edges[0].IdentityRedirect && result.IncompleteReasons.Count == 0, "Valid graph has unexpected gaps.");
    }

    private static void RootContextCanBeAttributedFromUniqueSuccessfulBind()
    {
        CSharpHlsRuntimeBindingImage root = Root() with { LoadContext = null };
        CSharpHlsRuntimeBindingClosureResult result = CSharpHlsRuntimeBindingClosureDiagnosticV1.Analyze(
            [root], [Loaded(DepId, DepPath, "ResultImageDefaultContext")],
            [Event(0, RootId, RootContext, DepId, "BinderResultContext", true, DepId, DepPath)], false, []);
        Require(!Has(result, "AnalyzerRootLoadContextNotObservedInAssemblyInventory"),
            "A unique successful binder requester context did not resolve the missing inventory context diagnostic.");
        Require(result.Edges.Count == 1 && result.Edges[0].RequesterEventLoadContext == RootContext,
            "The uniquely observed successful requester context was not used for root traversal.");
    }

    private static void RootContextWithoutUniqueSuccessfulBindRemainsGap()
    {
        CSharpHlsRuntimeBindingImage root = Root() with { LoadContext = null };
        CSharpHlsRuntimeBindingClosureResult noEvents = CSharpHlsRuntimeBindingClosureDiagnosticV1.Analyze(
            [root], [Loaded(DepId, DepPath, "Default")], [], false, []);
        Require(Has(noEvents, "AnalyzerRootLoadContextNotObservedInAssemblyInventory"),
            "A root with no binder events lost its load-context evidence gap.");

        CSharpHlsRuntimeBindingClosureResult failedOnly = CSharpHlsRuntimeBindingClosureDiagnosticV1.Analyze(
            [root], [Loaded(DepId, DepPath, "Default")],
            [Event(0, RootId, RootContext, DepId, "BinderResultContext", false, "", "")], false, []);
        Require(Has(failedOnly, "AnalyzerRootLoadContextNotObservedInAssemblyInventory"),
            "A failed-only bind was used to infer the root load context.");

        CSharpHlsRuntimeBindingClosureResult multiple = CSharpHlsRuntimeBindingClosureDiagnosticV1.Analyze(
            [root], [Loaded(DepId, DepPath, "Default")],
            [Event(0, RootId, RootContext, DepId, "BinderResultContext", true, DepId, DepPath),
             Event(1, RootId, "FixtureAnalyzerLoadContext #2", DepId, "BinderResultContext", true, DepId, DepPath)], false, []);
        Require(Has(multiple, "AnalyzerRootLoadContextNotObservedInAssemblyInventory"),
            "Multiple successful requester contexts were collapsed into a single inferred root context.");
    }

    private static void MissingRequesterIsIncomplete()
    {
        CSharpHlsRuntimeBindingClosureResult result = Analyze(
            [Event(0, "", "", DepId, "BinderResultContext", true, DepId, DepPath)], [Loaded(DepId, DepPath, "Default")]);
        Require(!result.ClosureComplete && Has(result, "PotentialUnobservedStaticReference"),
            "A static reference without an exact requester bind was not retained as a potential gap.");
    }

    private static void StaticReferenceWithoutObservedBindRemainsPotential()
    {
        CSharpHlsRuntimeBindingClosureResult result = Analyze([], [Loaded(DepId, DepPath, "Default")]);
        Require(!result.ClosureComplete && Has(result, "PotentialUnobservedStaticReference"),
            "An unobserved static AssemblyRef was treated as a proven runtime dependency or silently closed.");
    }

    private static void SuccessfulUnjoinableStopRemainsIncomplete()
    {
        CSharpHlsRuntimeBindingClosureResult result = Analyze(
            [Event(0, RootId, RootContext, DepId, "BinderResultContext", true, DepId, "C:\\fixture\\not-loaded.dll")],
            [Loaded(DepId, DepPath, "Default")]);
        Require(!result.ClosureComplete && Has(result, "ResultLoadRowMissing"),
            "A successful bind without an exact result path/image join was treated as complete.");
    }

    private static void FailedUnattributedStopRemainsIncomplete()
    {
        CSharpHlsRuntimeBindingEvent[] events =
        [
            Event(0, RootId, RootContext, DepId, "BinderResultContext", true, DepId, DepPath),
            Event(1, "", "", DepId, "BinderResultContext", false, "", "")
        ];
        CSharpHlsRuntimeBindingClosureResult result = Analyze(events, [Loaded(DepId, DepPath, "Default")]);
        Require(!result.ClosureComplete && Has(result, "FailedUnattributedReachableBindStop"),
            "A failed unattributed stop touching a reachable identity was ignored.");
        Require(result.Events.Single(x => x.EventIndex == 1).Status == "FailedUnattributedReachableStop",
            "A failed unattributed stop was conflated with an unattributed successful bind.");
    }

    private static void SuccessfulEventCountExcludesUnjoinedRows()
    {
        CSharpHlsRuntimeBindingClosureResult result = Analyze(
            [Event(0, RootId, RootContext, DepId, "BinderResultContext", true, DepId, DepPath),
             Event(1, RootId, RootContext, DepId, "BinderResultContext", true, DepId, "C:\\fixture\\missing.dll")],
            [Loaded(DepId, DepPath, "ResultImageDefaultContext")]);
        Require(!result.ClosureComplete && Has(result, "ResultLoadRowMissing"), "Unjoined successful event did not remain an incomplete reason.");
        Require(result.Edges.Count == 1 && result.Edges[0].SuccessfulEventCount == 1,
            "SuccessfulEventCount included an event without an exact result image join.");
        Require(result.Edges[0].ResolvedPath == DepPath && result.Edges[0].ResolvedImagePath == DepPath,
            "The edge did not preserve its observed result path and joined image path separately.");
        Require(result.Events.Single(x => x.EventIndex == 1).Status == "ResultLoadRowMissing",
            "The unjoined event result classification was not retained.");
    }

    private static void AmbiguousResultContextIsIncomplete()
    {
        CSharpHlsRuntimeBindingImage[] images = [Loaded(DepId, DepPath, "Default"), Loaded(DepId, DepPath, "Custom")];
        CSharpHlsRuntimeBindingClosureResult result = Analyze([Event(0, RootId, RootContext, DepId, "BinderResultContext", true, DepId, DepPath)], images);
        Require(!result.ClosureComplete && Has(result, "ResultLoadRowAmbiguous"), "Ambiguous result ALC was accepted.");
    }

    private static void WrongBytesAreIncomplete()
    {
        CSharpHlsRuntimeBindingImage wrong = Loaded(DepId, DepPath, "Default") with { ByteHashVerified = false };
        CSharpHlsRuntimeBindingClosureResult result = Analyze([Event(0, RootId, RootContext, DepId, "BinderResultContext", true, DepId, DepPath)], [wrong]);
        Require(!result.ClosureComplete && Has(result, "ResultImageBytesUnverified"), "Wrong image bytes were accepted.");
    }

    private static void FailedReachableBindIsIncomplete()
    {
        CSharpHlsRuntimeBindingClosureResult result = Analyze(
            [Event(0, RootId, RootContext, DepId, "BinderResultContext", false, "", "")], [Loaded(DepId, DepPath, "Default")]);
        Require(!result.ClosureComplete && Has(result, "FailedReachableBindOrProbe"), "Failed reachable bind was ignored.");
    }

    private static void RequesterContextMismatchIsIncomplete()
    {
        CSharpHlsRuntimeBindingClosureResult result = Analyze(
            [Event(0, RootId, "OtherContext", DepId, "BinderResultContext", true, DepId, DepPath)], [Loaded(DepId, DepPath, "Default")]);
        Require(!result.ClosureComplete && Has(result, "RequesterLoadContextMismatch"), "Requester ALC mismatch was ignored.");
    }

    private static void TruncatedEventsAreIncomplete()
    {
        CSharpHlsRuntimeBindingClosureResult result = CSharpHlsRuntimeBindingClosureDiagnosticV1.Analyze(
            [Root()], [Loaded(DepId, DepPath, "Default")],
            [Event(0, RootId, RootContext, DepId, "BinderResultContext", true, DepId, DepPath)], true, []);
        Require(!result.ClosureComplete && Has(result, "BinderEventStreamTruncated"), "Truncated event stream was treated as complete.");
    }

    private static void UnexpectedPayloadFieldIsRejected()
    {
        string[] fields = ["ClrInstanceID", "AssemblyName", "RequestingAssembly", "UnrecognizedField"];
        try
        {
            CSharpHlsRuntimeBindingClosureDiagnosticV1.ValidateBinderPayloadFields(291, fields);
            throw new InvalidOperationException("Unexpected binder field was accepted.");
        }
        catch (InvalidDataException) { }
    }

    private static CSharpHlsRuntimeBindingClosureResult Analyze(
        IReadOnlyList<CSharpHlsRuntimeBindingEvent> events, IReadOnlyList<CSharpHlsRuntimeBindingImage> loaded) =>
        CSharpHlsRuntimeBindingClosureDiagnosticV1.Analyze([Root()], loaded, events, false, []);

    private static CSharpHlsRuntimeBindingImage Root() =>
        new(RootId, "C:\\fixture\\root.dll", 128, Hash, RootContext, [DepId], true, true);

    private static CSharpHlsRuntimeBindingImage Loaded(string identity, string path, string? context) =>
        new(identity, path, 128, Hash, context, [], true, true);

    private static CSharpHlsRuntimeBindingEvent Event(int index, string requester, string requesterContext,
        string requested, string eventContext, bool success, string resultIdentity, string resultPath) =>
        new(index, 291, "AssemblyLoadStop", requester, requesterContext, requested, eventContext, success, resultIdentity, resultPath);

    private static bool Has(CSharpHlsRuntimeBindingClosureResult result, string prefix) =>
        result.IncompleteReasons.Any(x => x.StartsWith(prefix, StringComparison.Ordinal));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
