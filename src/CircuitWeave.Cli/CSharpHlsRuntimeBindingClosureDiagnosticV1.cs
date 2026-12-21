using System.Security.Cryptography;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace CircuitWeave.Cli;

/// <summary>Builds a bounded, diagnostic graph from explicitly observed CLR bind edges.</summary>
public static class CSharpHlsRuntimeBindingClosureDiagnosticV1
{
    public const string Schema = "circuitweave.csharp-hls-runtime-binding-closure-diagnostic/v1";
    public const int MaximumRoots = 64;
    public const int MaximumImages = 4096;
    public const int MaximumEvents = 8192;
    public const int MaximumReferencesPerImage = 2048;
    public const int MaximumImageBytes = 64 * 1024 * 1024;

    public static void ValidateBinderPayloadFields(int eventId, IReadOnlyList<string> payloadNames)
    {
        string[] allowed = eventId switch
        {
            290 => ["ClrInstanceID", "AssemblyName", "AssemblyPath", "RequestingAssembly", "AssemblyLoadContext", "RequestingAssemblyLoadContext"],
            291 => ["ClrInstanceID", "AssemblyName", "AssemblyPath", "RequestingAssembly", "AssemblyLoadContext", "RequestingAssemblyLoadContext", "Success", "ResultAssemblyName", "ResultAssemblyPath", "Cached"],
            292 => ["ClrInstanceID", "AssemblyName", "Stage", "AssemblyLoadContext", "Result", "ResultAssemblyName", "ResultAssemblyPath", "ErrorMessage"],
            _ => throw new InvalidDataException("Unexpected CLR binder event ID.")
        };
        if (payloadNames.Count > 32 || payloadNames.Distinct(StringComparer.Ordinal).Count() != payloadNames.Count ||
            payloadNames.Any(x => !allowed.Contains(x, StringComparer.Ordinal)))
            throw new InvalidDataException("Binder event contains duplicate or unexpected payload fields.");
    }

    public static bool IsSuccessfulResolutionAttempt(string result) => result switch
    {
        "0" => true, // CLR ETW: Success
        "1" or "2" or "3" or "4" or "5" => false, // NotFound, IncompatibleVersion, NameMismatch, Failure, Exception
        _ => throw new InvalidDataException("CLR ResolutionAttempted result is outside the documented 0..5 range.")
    };

    public static CSharpHlsRuntimeBindingClosureResult Analyze(
        IReadOnlyList<CSharpHlsRuntimeBindingImage> roots,
        IReadOnlyList<CSharpHlsRuntimeBindingImage> loadedImages,
        IReadOnlyList<CSharpHlsRuntimeBindingEvent> events,
        bool eventStreamTruncated,
        IReadOnlyList<string> roleAmbiguities)
    {
        if (roots.Count is 0 or > MaximumRoots || loadedImages.Count > MaximumImages || events.Count > MaximumEvents)
            throw new InvalidDataException("Runtime binding graph input is empty or outside its fixed bounds.");

        List<string> gaps = [];
        if (eventStreamTruncated) gaps.Add("BinderEventStreamTruncated");
        foreach (string ambiguity in roleAmbiguities.Take(MaximumRoots))
            gaps.Add("AnalyzerRoleAmbiguous:" + Bound(ambiguity, 160));

        Dictionary<string, CSharpHlsRuntimeBindingImage[]> loadedByPathIdentity = loadedImages
            .GroupBy(x => PathIdentity(x.Path, x.Identity), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        HashSet<string> reachable = new(roots.Select(x => CanonicalIdentity(x.Identity)), StringComparer.OrdinalIgnoreCase);
        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
        Queue<CSharpHlsRuntimeBindingImage> pending = [];
        List<CSharpHlsRuntimeBindingEdge> edges = [];
        List<CSharpHlsRuntimeBindingEventResult> eventResults = [];
        HashSet<string> encountered = new(StringComparer.OrdinalIgnoreCase);

        if (roots.Select(x => CanonicalIdentity(x.Identity)).Distinct(StringComparer.OrdinalIgnoreCase).Count() != roots.Count)
            gaps.Add("DuplicateAnalyzerRootIdentity");
        foreach (CSharpHlsRuntimeBindingImage root in roots)
        {
            if (!root.ByteHashVerified || !ValidSha(root.Sha256) || root.ByteLength < 128 || root.ByteLength > MaximumImageBytes)
                gaps.Add("AnalyzerRootBytePinInvalid:" + Bound(root.Identity, 160));
            if (!root.MetadataIdentityVerified)
                gaps.Add("AnalyzerRootMetadataIdentityMismatch:" + Bound(root.Identity, 160));
            if (root.References.Count > MaximumReferencesPerImage)
                gaps.Add("AnalyzerRootReferenceLimitExceeded:" + Bound(root.Identity, 160));
        }

        foreach (CSharpHlsRuntimeBindingImage root in roots)
        {
            string[] contexts = string.IsNullOrWhiteSpace(root.LoadContext)
                ? events.Where(x => x.EventId == 291 && x.Success && IdentityEquals(x.RequesterIdentity, root.Identity))
                    .Select(x => x.RequesterContext).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray()
                : [root.LoadContext!];
            if (string.IsNullOrWhiteSpace(root.LoadContext) && contexts.Length != 1)
                gaps.Add("AnalyzerRootLoadContextNotObservedInAssemblyInventory:" + Bound(root.Identity, 160));
            if (contexts.Length == 0) contexts = [""];
            foreach (string context in contexts) pending.Enqueue(root with { RequestScopeContext = context });
        }

        Dictionary<string, CSharpHlsRuntimeBindingEvent[]> bySourceRequest = events
            .Where(x => x.EventId == 291 && !string.IsNullOrWhiteSpace(x.RequesterIdentity) && !string.IsNullOrWhiteSpace(x.RequestedIdentity))
            .GroupBy(x => EventKey(x.RequesterIdentity, x.RequesterContext, x.RequestedIdentity), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        Dictionary<string, CSharpHlsRuntimeBindingEvent[]> byActivityId = events
            .Where(x => !string.IsNullOrWhiteSpace(x.ActivityId))
            .GroupBy(x => x.ActivityId!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);

        while (pending.Count > 0)
        {
            CSharpHlsRuntimeBindingImage source = pending.Dequeue();
            string sourceIdentity = CanonicalIdentity(source.Identity);
            string sourceContext = source.RequestScopeContext ?? source.LoadContext ?? string.Empty;
            string sourceVertex = VertexKey(sourceIdentity, sourceContext);
            if (!visited.Add(sourceVertex)) continue;
            if (source.References.Count > MaximumReferencesPerImage)
            {
                gaps.Add("ReferenceLimitExceeded:" + Bound(sourceIdentity, 160));
                continue;
            }
            foreach (string rawReference in source.References)
            {
                string requested = CanonicalIdentity(rawReference);
                string refKey = EventKey(sourceIdentity, sourceContext, requested);
                encountered.Add(refKey);
                if (!bySourceRequest.TryGetValue(refKey, out CSharpHlsRuntimeBindingEvent[]? matches))
                {
                    bool contextMismatch = events.Any(x => x.EventId == 291 && IdentityEquals(x.RequesterIdentity, sourceIdentity) &&
                        IdentityEquals(x.RequestedIdentity, requested) && !ContextEquals(x.RequesterContext, sourceContext));
                    gaps.Add((contextMismatch ? "RequesterLoadContextMismatch:" : "PotentialUnobservedStaticReference:") +
                        Bound(sourceIdentity, 120) + "->" + Bound(requested, 120));
                    continue;
                }

                CSharpHlsRuntimeBindingEvent[] successful = matches.Where(x => x.Success).ToArray();
                CSharpHlsRuntimeBindingEvent[] failed = matches.Where(x => !x.Success).ToArray();
                if (failed.Length > 0)
                    gaps.Add("FailedReachableBindOrProbe:" + Bound(sourceIdentity, 120) + "->" + Bound(requested, 120));
                if (successful.Length == 0)
                {
                    continue;
                }

                List<(CSharpHlsRuntimeBindingEvent Event, CSharpHlsRuntimeBindingImage? Image)> targets = new List<(CSharpHlsRuntimeBindingEvent Event, CSharpHlsRuntimeBindingImage? Image)>();
                foreach (CSharpHlsRuntimeBindingEvent e in successful)
                {
                    if (!ContextEquals(e.RequesterContext, sourceContext))
                    {
                        gaps.Add("RequesterLoadContextMismatch:" + Bound(sourceIdentity, 120) + "->" + Bound(requested, 120));
                        targets.Add((e, null));
                        eventResults.Add(Result(e, null, "RequesterLoadContextMismatch"));
                        continue;
                    }
                    CSharpHlsRuntimeBindingImage[] rows = loadedByPathIdentity.TryGetValue(PathIdentity(e.ResultPath, e.ResultIdentity), out CSharpHlsRuntimeBindingImage[]? found)
                        ? found : [];
                    if (rows.Length != 1)
                    {
                        gaps.Add(rows.Length == 0 ? "ResultLoadRowMissing:" + Bound(requested, 160) : "ResultLoadRowAmbiguous:" + Bound(requested, 160));
                        targets.Add((e, null));
                        eventResults.Add(Result(e, null, rows.Length == 0 ? "ResultLoadRowMissing" : "ResultLoadRowAmbiguous"));
                        continue;
                    }
                    CSharpHlsRuntimeBindingImage target = rows[0];
                    if (!PathEquals(e.ResultPath, target.Path) || !IdentityEquals(e.ResultIdentity, target.Identity))
                    {
                        gaps.Add("ResultPathOrIdentityMismatch:" + Bound(requested, 160));
                        targets.Add((e, null));
                        eventResults.Add(Result(e, target, "ResultPathOrIdentityMismatch"));
                        continue;
                    }
                    if (!target.ByteHashVerified || !ValidSha(target.Sha256) || target.ByteLength < 128 || target.ByteLength > MaximumImageBytes)
                    {
                        gaps.Add("ResultImageBytesUnverified:" + Bound(target.Identity, 160));
                        targets.Add((e, null));
                        eventResults.Add(Result(e, target, "ResultImageBytesUnverified"));
                        continue;
                    }
                    if (!target.MetadataIdentityVerified)
                    {
                        gaps.Add("ResultMetadataIdentityMismatch:" + Bound(target.Identity, 160));
                        targets.Add((e, null));
                        eventResults.Add(Result(e, target, "ResultMetadataIdentityMismatch"));
                        continue;
                    }
                    targets.Add((e, target));
                    eventResults.Add(Result(e, target, "SuccessfulResultJoined"));
                }

                string[] targetPins = targets.Where(x => x.Image is not null)
                    .Select(x => PathIdentity(x.Image!.Path, x.Image.Identity) + "|" + x.Image.Sha256)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (targetPins.Length != 1)
                {
                    if (targetPins.Length > 1) gaps.Add("MultipleSuccessfulResultImages:" + Bound(requested, 160));
                    else gaps.Add("NoVerifiedSuccessfulResultImage:" + Bound(requested, 160));
                    continue;
                }
                (CSharpHlsRuntimeBindingEvent Event, CSharpHlsRuntimeBindingImage? Image) selected = targets.First(x => x.Image is not null);
                CSharpHlsRuntimeBindingImage resolved = selected.Image!;
                int joinedSuccessfulEventCount = targets.Count(x => x.Image is not null &&
                    PathEquals(x.Event.ResultPath, resolved.Path) && IdentityEquals(x.Event.ResultIdentity, resolved.Identity) &&
                    PathEquals(x.Image.Path, resolved.Path) && IdentityEquals(x.Image.Identity, resolved.Identity) &&
                    x.Image.ByteLength == resolved.ByteLength && string.Equals(x.Image.Sha256, resolved.Sha256, StringComparison.OrdinalIgnoreCase) &&
                    x.Image.ByteHashVerified && x.Image.MetadataIdentityVerified);
                edges.Add(new CSharpHlsRuntimeBindingEdge(
                    source.Identity, source.LoadContext, sourceContext,
                    selected.Event.RequestedIdentity, requested, selected.Event.ResultIdentity, resolved.Identity,
                    selected.Event.EventContext, resolved.LoadContext, selected.Event.ResultPath, resolved.Path,
                    resolved.ByteLength, resolved.Sha256,
                    joinedSuccessfulEventCount, !IdentityEquals(requested, resolved.Identity),
                    ContextEquals(sourceContext, selected.Event.RequesterContext)));
                string resolvedIdentity = CanonicalIdentity(resolved.Identity);
                reachable.Add(resolvedIdentity);
                if (!string.IsNullOrWhiteSpace(resolved.LoadContext))
                    pending.Enqueue(resolved with { RequestScopeContext = resolved.LoadContext });
                else
                {
                    string[] targetContexts = events.Where(x => x.EventId == 291 && IdentityEquals(x.RequesterIdentity, resolved.Identity))
                        .Select(x => x.RequesterContext).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
                    if (targetContexts.Length == 0) gaps.Add("ResolvedImageLoadContextNotObserved:" + Bound(resolved.Identity, 160));
                    foreach (string context in targetContexts) pending.Enqueue(resolved with { RequestScopeContext = context });
                }
            }
        }

        HashSet<int> eventRowsWritten = new(eventResults.Select(x => x.EventIndex));
        foreach (CSharpHlsRuntimeBindingEvent e in events)
        {
            if (eventRowsWritten.Contains(e.EventIndex)) continue;
            if (e.EventId == 291 && !e.Success && string.IsNullOrWhiteSpace(e.RequesterIdentity))
            {
                bool touches = reachable.Contains(CanonicalIdentity(e.RequestedIdentity)) ||
                    reachable.Contains(CanonicalIdentity(e.ResultIdentity));
                eventResults.Add(Result(e, null, touches ? "FailedUnattributedReachableStop" : "FailedUnattributedUnjoinedStop"));
                if (touches) gaps.Add("FailedUnattributedReachableBindStop:" + Bound(e.RequestedIdentity, 160));
            }
            else if (e.EventId == 291 && string.IsNullOrWhiteSpace(e.RequesterIdentity))
            {
                bool touches = reachable.Contains(CanonicalIdentity(e.RequestedIdentity)) ||
                    reachable.Contains(CanonicalIdentity(e.ResultIdentity));
                eventResults.Add(Result(e, null, touches ? "UnattributedReachableBind" : "UnattributedUnjoined"));
                if (touches) gaps.Add("UnattributedReachableBind:" + Bound(e.RequestedIdentity, 160));
            }
            else if (e.EventId == 292 && !e.Success)
            {
                if (CorrelatesWithSuccessfulActivity(e))
                {
                    eventResults.Add(Result(e, null, "FailedResolutionStageBeforeSuccessfulStop"));
                    eventRowsWritten.Add(e.EventIndex);
                    continue;
                }
                bool touches = encountered.ContainsAnyRequest(e.RequestedIdentity);
                eventResults.Add(Result(e, null, touches ? "FailedReachableResolutionProbe" : "FailedResolutionProbeUnjoined"));
                if (touches) gaps.Add("FailedReachableResolutionProbe:" + Bound(e.RequestedIdentity, 160));
            }
            else if (e.EventId == 291 && !e.Success && !string.IsNullOrWhiteSpace(e.RequesterIdentity))
            {
                eventResults.Add(Result(e, null, "FailedReachableOrUnjoinedStop"));
                if (reachable.Contains(CanonicalIdentity(e.RequesterIdentity)))
                    gaps.Add("FailedReachableBindOrProbe:" + Bound(e.RequesterIdentity, 160) + "->" + Bound(e.RequestedIdentity, 120));
            }
            else
            {
                eventResults.Add(Result(e, null, "ObservedUnjoinedEvent"));
            }
            eventRowsWritten.Add(e.EventIndex);
        }

        string[] uniqueGaps = gaps.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        return new CSharpHlsRuntimeBindingClosureResult(
            Schema, "DiagnosticOnly", "NotAdmitted", uniqueGaps.Length == 0 ? "ObservedGraphComplete" : "Incomplete", uniqueGaps.Length == 0,
            roots.Count, visited.Count, edges.Count, events.Count,
            edges, eventResults.OrderBy(x => x.EventIndex).ToArray(), uniqueGaps,
            "Observed AssemblyLoadStop graph only; not mapped-byte proof, Csc consumption, generator callbacks, SDK closure, signed output evidence, or admission.");

        CSharpHlsRuntimeBindingEventResult Result(CSharpHlsRuntimeBindingEvent e, CSharpHlsRuntimeBindingImage? image, string status) =>
            new(e.EventIndex, e.EventId, e.EventName, status, e.RequesterIdentity, e.RequesterContext,
                e.RequestedIdentity, e.EventContext, e.Success, e.ResultIdentity, e.ResultPath,
                image?.LoadContext, image?.ByteLength, image?.Sha256);

        bool CorrelatesWithSuccessfulActivity(CSharpHlsRuntimeBindingEvent attempt)
        {
            if (string.IsNullOrWhiteSpace(attempt.ActivityId) || !byActivityId.TryGetValue(attempt.ActivityId, out CSharpHlsRuntimeBindingEvent[]? rows))
                return false;
            CSharpHlsRuntimeBindingEvent[] starts = rows.Where(x => x.EventId == 290).ToArray();
            CSharpHlsRuntimeBindingEvent[] stops = rows.Where(x => x.EventId == 291).ToArray();
            if (starts.Length != 1 || stops.Length != 1) return false;
            CSharpHlsRuntimeBindingEvent start = starts[0], stop = stops[0];
            return stop.Success && IdentityEquals(start.RequestedIdentity, stop.RequestedIdentity) &&
                   IdentityEquals(start.RequestedIdentity, attempt.RequestedIdentity) &&
                   IdentityEquals(start.RequesterIdentity, stop.RequesterIdentity) &&
                   ContextEquals(start.RequesterContext, stop.RequesterContext) &&
                   ContextEquals(start.EventContext, stop.EventContext) &&
                   ContextEquals(start.EventContext, attempt.EventContext);
        }
    }

    public static IReadOnlyList<string> ReadAssemblyReferences(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 128 or > MaximumImageBytes) throw new InvalidDataException("Runtime image is outside the PE byte bound.");
        using MemoryStream stream = new(bytes.ToArray(), writable: false);
        using PEReader pe = new(stream);
        if (!pe.HasMetadata) throw new InvalidDataException("Runtime image has no PE metadata.");
        MetadataReader reader = pe.GetMetadataReader();
        if (!reader.IsAssembly) throw new InvalidDataException("Runtime image is not an assembly.");
        List<string> references = [];
        foreach (AssemblyReferenceHandle handle in reader.AssemblyReferences)
        {
            AssemblyReference reference = reader.GetAssemblyReference(handle);
            string name = reader.GetString(reference.Name);
            string culture = reference.Culture.IsNil ? "neutral" : reader.GetString(reference.Culture);
            string token = PublicKeyToken(reader.GetBlobBytes(reference.PublicKeyOrToken), (reference.Flags & AssemblyFlags.PublicKey) != 0);
            references.Add($"{name},Version={reference.Version},Culture={culture},PublicKeyToken={token}");
            if (references.Count > MaximumReferencesPerImage) throw new InvalidDataException("Runtime image has too many AssemblyRef rows.");
        }
        return references;
    }

    public static string ReadAssemblyIdentity(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 128 or > MaximumImageBytes) throw new InvalidDataException("Runtime image is outside the PE byte bound.");
        using MemoryStream stream = new(bytes.ToArray(), writable: false);
        using PEReader pe = new(stream);
        if (!pe.HasMetadata) throw new InvalidDataException("Runtime image has no PE metadata.");
        MetadataReader reader = pe.GetMetadataReader();
        if (!reader.IsAssembly) throw new InvalidDataException("Runtime image is not an assembly.");
        AssemblyDefinition definition = reader.GetAssemblyDefinition();
        string name = reader.GetString(definition.Name);
        string culture = definition.Culture.IsNil ? "neutral" : reader.GetString(definition.Culture);
        string token = PublicKeyToken(reader.GetBlobBytes(definition.PublicKey), true);
        return $"{name},Version={definition.Version},Culture={culture},PublicKeyToken={token}";
    }

    private static CSharpHlsRuntimeBindingEventResult Result(CSharpHlsRuntimeBindingEvent e, CSharpHlsRuntimeBindingImage? image, string status) =>
        new(e.EventIndex, e.EventId, e.EventName, status, e.RequesterIdentity, e.RequesterContext,
            e.RequestedIdentity, e.EventContext, e.Success, e.ResultIdentity, e.ResultPath,
            image?.LoadContext, image?.ByteLength, image?.Sha256);

    private static string EventKey(string requester, string requesterContext, string requested) =>
        CanonicalIdentity(requester) + "\0" + (requesterContext ?? string.Empty) + "\0" + CanonicalIdentity(requested);
    private static string VertexKey(string identity, string context) => identity + "\0" + (context ?? string.Empty);
    private static bool ContextEquals(string? left, string? right) => string.Equals(left ?? string.Empty, right ?? string.Empty, StringComparison.Ordinal);
    private static string PathIdentity(string path, string identity) => Path.GetFullPath(path) + "\0" + CanonicalIdentity(identity);
    private static bool PathEquals(string left, string right) => string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    private static bool IdentityEquals(string left, string right) => string.Equals(CanonicalIdentity(left), CanonicalIdentity(right), StringComparison.OrdinalIgnoreCase);
    private static string CanonicalIdentity(string value) => (value ?? string.Empty).Replace(", ", ",", StringComparison.Ordinal).Trim();
    private static bool ValidSha(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);
    private static string Bound(string value, int maximum) => value.Length <= maximum ? value : value[..maximum];
    private static string PublicKeyToken(byte[] keyOrToken, bool hasFullPublicKey)
    {
        if (keyOrToken.Length == 0) return "null";
        if (!hasFullPublicKey) return Convert.ToHexStringLower(keyOrToken);
        byte[] hash = SHA1.HashData(keyOrToken);
        byte[] token = hash[^8..]; Array.Reverse(token);
        return Convert.ToHexStringLower(token);
    }

    private static bool ContainsAnyRequest(this HashSet<string> requests, string requestedIdentity) =>
        requests.Any(x => x.EndsWith("\0" + CanonicalIdentity(requestedIdentity), StringComparison.OrdinalIgnoreCase));
}

public sealed record CSharpHlsRuntimeBindingImage(
    string Identity, string Path, long ByteLength, string Sha256, string? LoadContext,
    IReadOnlyList<string> References, bool ByteHashVerified, bool MetadataIdentityVerified,
    string? RequestScopeContext = null);

public sealed record CSharpHlsRuntimeBindingEvent(
    int EventIndex, int EventId, string EventName, string RequesterIdentity, string RequesterContext,
    string RequestedIdentity, string EventContext, bool Success, string ResultIdentity, string ResultPath,
    string? ActivityId = null, string? RelatedActivityId = null);

public sealed record CSharpHlsRuntimeBindingEdge(
    string RequesterIdentity, string? RequesterImageLoadContext, string RequesterEventLoadContext,
    string RequestedIdentity, string MetadataReferenceIdentity, string ResolvedIdentity, string ResolvedImageIdentity,
    string EventResultLoadContext, string? ResolvedImageLoadContext, string ResolvedPath, string ResolvedImagePath, long ResolvedByteLength,
    string ResolvedSha256, int SuccessfulEventCount, bool IdentityRedirect, bool RequesterContextMatched);

public sealed record CSharpHlsRuntimeBindingEventResult(
    int EventIndex, int EventId, string EventName, string Status, string RequesterIdentity,
    string RequesterEventLoadContext, string RequestedIdentity, string EventLoadContext,
    bool Success, string ResultIdentity, string ResultPath, string? ResolvedImageLoadContext,
    long? ResolvedByteLength, string? ResolvedSha256);

public sealed record CSharpHlsRuntimeBindingClosureResult(
    string Schema, string Qualification, string Admission, string Status, bool ClosureComplete,
    int RootCount, int ReachableImageCount, int JoinedEdgeCount, int BinderEventCount,
    IReadOnlyList<CSharpHlsRuntimeBindingEdge> Edges,
    IReadOnlyList<CSharpHlsRuntimeBindingEventResult> Events,
    IReadOnlyList<string> IncompleteReasons, string Limitation);
