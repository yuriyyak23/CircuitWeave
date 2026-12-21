using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>Read-only corroboration of an externally pinned, primary-module scalar body observation.</summary>
internal static class ObservedBodyFactsAudit
{
    private static readonly Guid Sha256Document = new("8829d00f-11b8-4213-878b-770e8597ac16");
    private static readonly JsonSerializerOptions ExactJson = new()
    {
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };
    private static readonly JsonSerializerOptions SourceMapDigestJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };
    private static readonly Dictionary<short, OpCode> Opcodes = typeof(OpCodes).GetFields()
        .Where(field => field.FieldType == typeof(OpCode)).Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(op => op.Value);

    public static int Run(string[] args)
    {
        try
        {
            Require(args.Length == 9, "Expected policy, policy SHA-256, facts, capture, PE, PDB and source.");
            byte[] policyBytes = ReadPinned(args[2], args[3], 65_536);
            Policy policy = Parse<Policy>(policyBytes);
            Require(policy.Schema == "circuitweave.observed-body-audit-policy/v1" &&
                policy.Roots is { Length: >= 1 and <= 32 } && policy.Roots.All(r => r is not null) &&
                policy.Roots.Select(r => r.Token).Distinct().Count() == policy.Roots.Length &&
                !string.IsNullOrWhiteSpace(policy.SourceDocument) &&
                !string.IsNullOrWhiteSpace(policy.AssemblyName), "Invalid external body audit policy.");
            byte[] factsBytes = ReadPinned(args[4], policy.FactsSha256, 16 * 1024 * 1024);
            _ = ReadPinned(args[5], policy.CaptureSha256, 16 * 1024 * 1024);
            byte[] peBytes = ReadPinned(args[6], policy.PeSha256, 32 * 1024 * 1024);
            byte[] pdbBytes = ReadPinned(args[7], policy.PdbSha256, 32 * 1024 * 1024);
            _ = ReadPinned(args[8], policy.SourceSha256, 4 * 1024 * 1024);
            Facts facts = Parse<Facts>(factsBytes);
            using PEReader pe = new PEReader(new MemoryStream(peBytes, writable: false));
            using MetadataReaderProvider pdbProvider = MetadataReaderProvider.FromPortablePdbStream(
                new MemoryStream(pdbBytes, writable: false));
            MetadataReader metadata = pe.GetMetadataReader();
            MetadataReader pdb = pdbProvider.GetMetadataReader();
            byte[] id = pdb.DebugMetadataHeader?.Id.ToArray() ?? [];
            Require(id.Length == 20 && pe.ReadDebugDirectory().Any(entry =>
                entry.Type == DebugDirectoryEntryType.CodeView &&
                pe.ReadCodeViewDebugDirectoryData(entry).Guid == new Guid(id.AsSpan(0, 16)) &&
                entry.Stamp == BinaryPrimitives.ReadUInt32LittleEndian(id.AsSpan(16))),
                "Portable PDB CodeView identity mismatch.");
            Require(metadata.IsAssembly &&
                metadata.GetString(metadata.GetAssemblyDefinition().Name) == policy.AssemblyName &&
                metadata.GetGuid(metadata.GetModuleDefinition().Mvid) == policy.ModuleMvid,
                "PE assembly or module MVID differs from policy.");
            (int Methods, int Edges, int Rows) audit = CheckFacts(facts, policy, pe, metadata, pdb);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "circuitweave.observed-body-audit/v1",
                status = "CandidateOnly",
                policySha256 = args[3], policy.FactsSha256, policy.CaptureSha256, policy.PeSha256,
                policy.PdbSha256, policy.SourceSha256, policy.ModuleMvid,
                roots = policy.Roots, methods = audit.Methods, edges = audit.Edges, rows = audit.Rows,
                sourceAdmission = "NotRun", independentHardwareVerification = "NotRun",
                methodIdentityDigests = "RecomputedFromPeMetadata",
                captureLinkage = "NotEstablished",
                graphAndContractDigests = "NotEstablished",
                sourceMapCompleteness = "NotEstablished",
                sourceMapIrMapping = "NotEstablished",
                scope = "Primary-module static primitive methods, explicit direct calls and one pinned PDB source document."
            }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException or JsonException or BadImageFormatException or OverflowException
            or IndexOutOfRangeException)
        {
            Console.Error.WriteLine("CWOB01: " + ex.Message);
            return 2;
        }
    }

    private static (int Methods, int Edges, int Rows) CheckFacts(Facts f, Policy p, PEReader pe,
        MetadataReader metadata, MetadataReader pdb)
    {
        Require(f.Schema == "hybridcpu.hardwarebridge.observed-csc-body-facts/v1" &&
            f.CaptureSha256 == p.CaptureSha256 && f.PeSha256 == p.PeSha256 && f.PdbSha256 == p.PdbSha256 &&
            f.Methods is { Length: >= 1 and <= 128 } && f.CallGraph is not null &&
            f.Methods.All(method => method?.Identity is { StableIdentity.Length: > 0 and <= 2048,
                GenericTypeArguments: not null, GenericMethodArguments: not null } && method.SourceMap is not null),
            "Facts schema, parent pins or method inventory mismatch.");
        Graph g = f.CallGraph!;
        Require(g.SchemaId == "hybridcpu.managed-call-graph/v1" && g.SchemaVersion == 1 && g.BodyWorldMode == 0 &&
            g.RootIdentities?.Length == p.Roots.Length && g.Edges is { Length: <= 4096 } &&
            g.Edges.All(edge => edge is { CallerIdentity.Length: > 0 and <= 2048,
                CalleeIdentity.Length: > 0 and <= 2048 }) &&
            g.MethodIdentities?.Length == f.Methods.Length &&
            g.CompilationOrder?.Length == f.Methods.Length &&
            g.CompilationOrder.All(identity => !string.IsNullOrWhiteSpace(identity)) &&
            g.Sccs?.Length == f.Methods.Length &&
            g.Sccs.All(scc => scc?.MethodIdentities is { Length: 1 }) &&
            IsSha(g.GraphDigest) && IsSha(g.ContractDigest) &&
            !g.HasRuntimeAuthority && !g.OwnsNativeAotReachability && !g.HasBoundedRecursion &&
            g.RecursionProofs is { Length: 0 } && g.MaximumRecursionStackBytes == 0 &&
            g.BoundedRecursionOptionsDigest == "" && g.ExactGenericInstantiationCount == 0 &&
            g.ExactAotGenericsContractDigest == "", "Graph exceeds the audited static acyclic scope.");
        Dictionary<int, ObservedMethod> methods = f.Methods.ToDictionary(m => m.Identity.MetadataToken);
        Dictionary<string, ObservedMethod> identities = f.Methods.ToDictionary(m => m.Identity.StableIdentity, StringComparer.Ordinal);
        Require(g.MethodIdentities.SequenceEqual(identities.Keys.Order(StringComparer.Ordinal)) &&
            g.CompilationOrder.Distinct(StringComparer.Ordinal).Count() == methods.Count &&
            g.CompilationOrder.Length == methods.Count && g.CompilationOrder.All(identities.ContainsKey) &&
            f.Methods.Select(method => method.Identity.StableIdentity).SequenceEqual(g.CompilationOrder),
            "Graph method inventory or ordering differs.");
        Require(g.RootIdentities.SequenceEqual(p.Roots.Select(r =>
            methods.TryGetValue(r.Token, out ObservedMethod? method) &&
            method.Identity.DeclaringType == r.Type && method.Identity.MethodName == r.Method &&
            method.Identity.CanonicalSignature == r.Signature
                ? method.Identity.StableIdentity : throw new InvalidDataException("Root MethodDef policy mismatch."))),
            "Graph root identities or ordering differ.");
        Require(g.Sccs.Length == methods.Count && g.Sccs.SelectMany(s => s.MethodIdentities)
            .SequenceEqual(g.MethodIdentities) && g.Sccs.All(s => !s.IsRecursive &&
                s.MethodIdentities.Length == 1 && s.StableId == "scc:" +
                    Sha(System.Text.Encoding.UTF8.GetBytes(s.MethodIdentities[0]))),
            "Graph SCC inventory differs from singleton acyclic scope.");

        HashSet<(string Caller, string Callee, int Offset, int Token)> observedEdges = new HashSet<(string Caller, string Callee, int Offset, int Token)>();
        int rows = 0;
        foreach (ObservedMethod method in f.Methods)
        {
            MethodIdentity m = method.Identity;
            Require(m.MetadataToken is > 0x06000000 and <= 0x06ffffff &&
                m.SchemaId == "hybridcpu.managed-method/v1" && m.GenericTypeArguments.Length == 0 &&
                m.GenericMethodArguments.Length == 0 && !m.DependsOnFileSystemPath && !m.DependsOnMvid,
                "Only primary-module closed MethodDef identities are audited.");
            int rowNumber = m.MetadataToken & 0xffffff;
            Require(rowNumber <= metadata.MethodDefinitions.Count &&
                rowNumber <= pdb.GetTableRowCount(TableIndex.MethodDebugInformation),
                "MethodDef token row is outside the PE/PDB tables.");
            MethodDefinitionHandle handle = MetadataTokens.MethodDefinitionHandle(rowNumber);
            MethodDefinition definition = metadata.GetMethodDefinition(handle);
            TypeDefinition type = metadata.GetTypeDefinition(definition.GetDeclaringType());
            string ns = metadata.GetString(type.Namespace);
            string typeName = metadata.GetString(type.Name);
            Require(type.GetDeclaringType().IsNil && type.GetGenericParameters().Count == 0 &&
                (ns.Length == 0 ? typeName : ns + "." + typeName) == m.DeclaringType &&
                metadata.GetString(definition.Name) == m.MethodName && definition.RelativeVirtualAddress > 0 &&
                (definition.Attributes & MethodAttributes.Static) != 0 &&
                metadata.GetString(metadata.GetModuleDefinition().Name) == m.ModuleName &&
                AssemblyIdentity(metadata) == m.AssemblyIdentity &&
                PrimitiveSignature(metadata.GetBlobReader(definition.Signature)) == m.CanonicalSignature &&
                m.IdentityDigest == MethodIdentityDigest(m) &&
                m.StableIdentity == $"mmid:{m.IdentityDigest}:{m.DeclaringType}.{m.MethodName}{m.CanonicalSignature}",
                "Claimed static primitive MethodDef identity differs from PE metadata.");
            MethodBodyBlock body = pe.GetMethodBody(definition.RelativeVirtualAddress);
            Require(body.ExceptionRegions.Length == 0, "Exception handling lies outside this body audit.");
            (HashSet<int> offsets, List<(int Offset, int Token)> calls) = InspectIl(body.GetILReader());
            foreach ((int Offset, int Token) call in calls)
            {
                Require(methods.TryGetValue(call.Token, out ObservedMethod? callee) && callee is not null,
                    "IL direct call leaves the declared primary-module body closure.");
                observedEdges.Add((m.StableIdentity, callee!.Identity.StableIdentity, call.Offset, call.Token));
            }
            rows += CheckSourceMap(method.SourceMap, m, p, pdb, handle, offsets);
        }

        Require(g.Edges.SequenceEqual(g.Edges.OrderBy(e => e.CallerIdentity, StringComparer.Ordinal)
            .ThenBy(e => e.CallerIlOffset).ThenBy(e => e.CalleeIdentity, StringComparer.Ordinal)),
            "Graph edges are not ordered by caller identity, IL offset and callee identity.");
        Dictionary<string, int> order = g.CompilationOrder.Select((identity, index) => (identity, index))
            .ToDictionary(item => item.identity, item => item.index, StringComparer.Ordinal);
        foreach (Edge e in g.Edges)
        {
            if (!identities.TryGetValue(e.CallerIdentity, out ObservedMethod? caller) ||
                !identities.TryGetValue(e.CalleeIdentity, out ObservedMethod? callee) ||
                !order.TryGetValue(e.CallerIdentity, out int callerOrder) ||
                !order.TryGetValue(e.CalleeIdentity, out int calleeOrder))
                throw new InvalidDataException("Graph edge references an undeclared method identity.");
            Require(!e.IsDispatchCandidate && !e.IsFunctionPointerTarget && !e.IsTypeInitializerTarget &&
                observedEdges.Remove((e.CallerIdentity, e.CalleeIdentity, e.CallerIlOffset, e.MetadataToken)) &&
                calleeOrder < callerOrder &&
                e.StableId == $"{caller.Identity.IdentityDigest}:{e.CallerIlOffset:x4}->{callee.Identity.IdentityDigest}",
                "Graph edge differs from a unique decoded direct call or callee-first ordering.");
        }
        Require(observedEdges.Count == 0, "Graph omitted one or more decoded direct calls.");
        Dictionary<string, int> depths = new Dictionary<string, int>(StringComparer.Ordinal);
        HashSet<string> reached = new HashSet<string>(StringComparer.Ordinal);
        foreach (string method in g.CompilationOrder)
            depths.Add(method, 1 + g.Edges.Where(e => e.CallerIdentity == method)
                .Select(e => depths[e.CalleeIdentity]).DefaultIfEmpty().Max());
        Stack<string> pending = new Stack<string>(g.RootIdentities);
        while (pending.TryPop(out string? method))
            if (reached.Add(method))
                foreach (Edge e in g.Edges.Where(edge => edge.CallerIdentity == method))
                    pending.Push(e.CalleeIdentity);
        Require(reached.Count == methods.Count && g.MaximumAcyclicDepth == depths.Values.Max() &&
            g.MaximumDynamicDepth == g.MaximumAcyclicDepth, "Graph reachability or depth claim differs.");
        return (methods.Count, g.Edges.Length, rows);
    }

    private static int CheckSourceMap(SourceMap map, MethodIdentity method, Policy policy,
        MetadataReader pdb, MethodDefinitionHandle handle, HashSet<int> offsets)
    {
        Require(map.PeSha256 == policy.PeSha256 && map.PdbSha256 == policy.PdbSha256 && IsSha(map.Digest) &&
            map.Rows is { Length: >= 1 and <= 8192 }, "Source-map parents, digest or row budget differ.");
        byte[] digestInput = JsonSerializer.SerializeToUtf8Bytes(new
        {
            SchemaId = "hybridcpu.managed-source-map/v1",
            map.PeSha256,
            map.PdbSha256,
            map.Rows
        }, SourceMapDigestJson);
        Require(Sha(digestInput) == map.Digest, "Source-map digest differs from its canonical contents.");
        MethodDebugInformation info = pdb.GetMethodDebugInformation(handle);
        SequencePoint[] points = info.GetSequencePoints().Take(8193).ToArray();
        Require(points.Length <= 8192 && points.Zip(points.Skip(1)).All(pair => pair.First.Offset < pair.Second.Offset),
            "PDB sequence points exceed bounds or are not ordered.");
        bool visible = false;
        int previous = -1;
        foreach (MapRow row in map.Rows)
        {
            Require(row is not null, "Source-map row must be an object.");
            Require(row!.Symbol == method.StableIdentity && row.MethodToken == method.MetadataToken &&
                row.IrIndex > previous && offsets.Contains(row.IlOffset), "Source-map row has wrong owner, index or IL offset.");
            previous = row.IrIndex;
            int from = 0, to = points.Length;
            while (from < to)
            {
                int index = from + (to - from) / 2;
                if (points[index].Offset <= row.IlOffset)
                    from = index + 1;
                else
                    to = index;
            }
            SequencePoint? point = from == 0 ? null : points[from - 1];
            if (point is not { IsHidden: false } known)
            {
                Require(row.Document is null && row.DocumentChecksum is null && row.Line is null && row.Column is null,
                    "Nonvisible PDB point carries a source-map claim.");
                continue;
            }
            Document doc = pdb.GetDocument(known.Document.IsNil ? info.Document : known.Document);
            string checksum = Convert.ToHexString(pdb.GetBlobBytes(doc.Hash));
            Require(pdb.GetGuid(doc.HashAlgorithm) == Sha256Document &&
                pdb.GetString(doc.Name) == policy.SourceDocument && row.Document == policy.SourceDocument &&
                checksum == policy.SourceSha256.ToUpperInvariant() && row.DocumentChecksum == checksum &&
                row.Line == known.StartLine && row.Column == known.StartColumn, "PDB document, source bytes or sequence-point location differ.");
            visible = true;
        }
        Require(visible, "Method has no visible point in the pinned source document.");
        return map.Rows.Length;
    }

    private static (HashSet<int>, List<(int Offset, int Token)>) InspectIl(BlobReader reader)
    {
        Require(reader.Length is >= 1 and <= 16_384, "IL exceeds audit bounds.");
        HashSet<int> offsets = new HashSet<int>();
        List<(int Offset, int Token)> calls = new List<(int Offset, int Token)>();
        while (reader.RemainingBytes != 0)
        {
            int offset = reader.Offset;
            offsets.Add(offset);
            int first = reader.ReadByte();
            Require(first != 0xfe || reader.RemainingBytes > 0, "Truncated extended IL opcode.");
            short code = (short)(first == 0xfe ? 0xfe00 | reader.ReadByte() : first);
            Require(Opcodes.TryGetValue(code, out OpCode op), "Unknown IL opcode.");
            Require(op != OpCodes.Callvirt && op != OpCodes.Calli && op != OpCodes.Newobj &&
                op != OpCodes.Ldftn && op != OpCodes.Ldvirtftn && op != OpCodes.Jmp,
                "Non-direct call or address-taking instruction lies outside this audit.");
            if (op == OpCodes.Call)
            {
                Require(reader.RemainingBytes >= sizeof(int), "Truncated IL call operand.");
                calls.Add((offset, reader.ReadInt32()));
                continue;
            }
            int bytes = op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineBrTarget or OperandType.InlineI or OperandType.InlineField or
                OperandType.InlineString or OperandType.InlineSig or OperandType.InlineTok or
                OperandType.InlineType or OperandType.ShortInlineR => 4,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch when reader.RemainingBytes >= sizeof(int) => checked(4 * reader.ReadInt32()),
                _ => throw new InvalidDataException("Unsupported IL operand.")
            };
            Require(bytes >= 0 && bytes <= reader.RemainingBytes, "Truncated IL operand.");
            reader.Offset += bytes;
        }
        return (offsets, calls);
    }

    private static string AssemblyIdentity(MetadataReader metadata)
    {
        AssemblyDefinition assembly = metadata.GetAssemblyDefinition();
        Require(assembly.PublicKey.IsNil, "Public-key assembly identity lies outside this audit.");
        return $"{metadata.GetString(assembly.Name)},{assembly.Version}," +
            (assembly.Culture.IsNil ? "neutral" : metadata.GetString(assembly.Culture)) + ",none";
    }

    private static string MethodIdentityDigest(MethodIdentity method)
    {
        string descriptor = string.Join('|', "hybridcpu.managed-method/v1",
            method.AssemblyIdentity, method.ModuleName,
            method.MetadataToken.ToString("x8", System.Globalization.CultureInfo.InvariantCulture),
            method.DeclaringType, method.MethodName, method.CanonicalSignature);
        return Sha(System.Text.Encoding.UTF8.GetBytes(descriptor));
    }

    private static string PrimitiveSignature(BlobReader blob)
    {
        SignatureHeader header = blob.ReadSignatureHeader();
        int count = blob.ReadCompressedInteger();
        Require(header.RawValue == 0 && count is >= 0 and <= 32, "Only default static primitive signatures are audited.");
        string result = Primitive(blob.ReadSignatureTypeCode());
        string[] parameters = new string[count];
        for (int i = 0; i < parameters.Length; i++)
            parameters[i] = Primitive(blob.ReadSignatureTypeCode());
        Require(blob.RemainingBytes == 0, "Trailing method signature bytes.");
        return "(" + string.Join(",", parameters) + "):" + result;
    }

    private static string Primitive(SignatureTypeCode code) => code switch
    {
        SignatureTypeCode.Void or SignatureTypeCode.Boolean or SignatureTypeCode.Char or
        SignatureTypeCode.SByte or SignatureTypeCode.Byte or SignatureTypeCode.Int16 or
        SignatureTypeCode.UInt16 or SignatureTypeCode.Int32 or SignatureTypeCode.UInt32 or
        SignatureTypeCode.Int64 or SignatureTypeCode.UInt64 => "System." + code,
        _ => throw new InvalidDataException("Nonprimitive or unsupported MethodDef signature.")
    };

    private static byte[] ReadPinned(string path, string expected, int limit)
    {
        Require(IsSha(expected) && Path.IsPathFullyQualified(path) && Path.GetFullPath(path) == path,
            "Expected canonical absolute file path and lowercase SHA-256 pin.");
        for (string? part = path; part is not null; part = Path.GetDirectoryName(part))
            Require((File.GetAttributes(part) & FileAttributes.ReparsePoint) == 0, "Linked audit input refused.");
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(stream.Length > 0 && stream.Length <= limit, "Audit input byte budget exceeded.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        Require(stream.ReadByte() == -1 && Sha(bytes) == expected, "Audit input differs from expected SHA-256.");
        return bytes;
    }

    private static T Parse<T>(byte[] bytes)
    {
        using JsonDocument json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 24 });
        void Check(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Object)
            {
                HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonProperty entry in value.EnumerateObject())
                {
                    Require(names.Add(entry.Name), "Duplicate audit JSON property.");
                    Check(entry.Value);
                }
            }
            else if (value.ValueKind == JsonValueKind.Array)
                foreach (JsonElement entry in value.EnumerateArray())
                    Check(entry);
        }
        Check(json.RootElement);
        return JsonSerializer.Deserialize<T>(bytes, ExactJson) ??
            throw new InvalidDataException("Missing audit JSON object.");
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool IsSha(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static void Require(bool check, string message)
    {
        if (!check) throw new InvalidDataException(message);
    }

    private sealed record Root(string Type, string Method, string Signature, int Token);
    private sealed record Policy(string Schema, string FactsSha256, string CaptureSha256, string PeSha256,
        string PdbSha256, string SourceSha256, string SourceDocument, string AssemblyName, Guid ModuleMvid, Root[] Roots);
    private sealed record Facts(string Schema, string CaptureSha256, string PeSha256, string PdbSha256,
        Graph CallGraph, ObservedMethod[] Methods);
    private sealed record Graph(string SchemaId, int SchemaVersion, int BodyWorldMode, string[] RootIdentities,
        string[] MethodIdentities, Edge[] Edges, Scc[] Sccs, string[] CompilationOrder, int MaximumAcyclicDepth,
        string GraphDigest, string ContractDigest, JsonElement[] RecursionProofs, int MaximumDynamicDepth,
        string BoundedRecursionOptionsDigest, int MaximumRecursionStackBytes, int ExactGenericInstantiationCount,
        string ExactAotGenericsContractDigest, bool HasRuntimeAuthority, bool OwnsNativeAotReachability, bool HasBoundedRecursion);
    private sealed record ObservedMethod(MethodIdentity Identity, SourceMap SourceMap);
    private sealed record MethodIdentity(string SchemaId, string AssemblyIdentity, string ModuleName, int MetadataToken,
        string DeclaringType, string MethodName, string CanonicalSignature, string StableIdentity, string IdentityDigest,
        string[] GenericTypeArguments, string[] GenericMethodArguments, bool DependsOnFileSystemPath, bool DependsOnMvid);
    private sealed record Edge(string StableId, string CallerIdentity, string CalleeIdentity, int CallerIlOffset,
        int MetadataToken, bool IsDispatchCandidate, bool IsFunctionPointerTarget, bool IsTypeInitializerTarget);
    private sealed record Scc(string StableId, string[] MethodIdentities, bool IsRecursive);
    private sealed record SourceMap(string PeSha256, string PdbSha256, MapRow[] Rows, string Digest);
    private sealed record MapRow(string Symbol, int MethodToken, int IlOffset, int IrIndex, string? Document,
        string? DocumentChecksum, int? Line, int? Column);
}
