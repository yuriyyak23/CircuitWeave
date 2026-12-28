using System.Text;
using System.Security.Cryptography;
using CircuitWeave.Bindings.Resolution;
using System.Text.Json;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification;
using CircuitWeave.Verification.IndependentLadder;

// All test source, RTL and simulator are independently hand-written FIXTURES.
// They exercise the evidence contract; they do NOT qualify a real RTL backend.
static void Check(bool value, string message)
{
    if (!value) throw new InvalidOperationException(message);
}
static string Sha(string text) => ImmutableVerificationEvidence.HashText(text);
static void Write(string path, string content) => File.WriteAllText(path, content, new UTF8Encoding(false));
static VerificationEvidence Stage(VerificationLadderResult r, VerificationStage stage) =>
    r.Evidence.Single(x => x.Stage == stage);

if (args.Contains("--fg-aud-sta-oracle", StringComparer.Ordinal))
{
    PinnedStaOracleChecks.Run();
    return;
}

var root = Path.Combine(Path.GetTempPath(), "cw-p06-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var sourceFile = Path.Combine(root, "frozen.cs");
    var lockFile = Path.Combine(root, "binding.lock.json");
    var hwirFile = Path.Combine(root, "design.hwir.json");
    var oracleFile = Path.Combine(root, "independent-oracle.cs");
    var rtlFile = Path.Combine(root, "candidate.sv");
    var simFile = Path.Combine(root, "fixture-simulator.sh");
    Write(sourceFile, "static ulong AddWord(ulong a, ulong b) => unchecked((ulong)(long)(int)((uint)a+(uint)b));");
    Write(oracleFile, "independently pinned Golden fixture, not a generated RTL oracle");
    var sample = HardwareManifestCodec.LoadFile("samples/HybridCPU/bindings.v0.2.json");
    var original = sample.Bindings.Single(x => x.BindingId == "hybridcpu.scalar.addword.v1");
    var source = original.Source with
    {
        Assembly = "YAKSys_Hybrid_CPU",
        SourceDigest = ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(sourceFile)),
        SymbolDigest = new string('b',64)
    };
    var binding = original with
    {
        Source = source,
        Hardware = original.Hardware with { Signedness = "unsigned" },
        Policy = original.Policy with
        {
            RequiredLadder = ["SourceIdentity", "CanonicalHwir", "GoldenVectors",
                "RtlSimulation", "BoundedFormal", "RtlEquivalence"]
        }
    };
    var manifest = sample with { Bindings = [binding] };
    var symbol = new HwSourceSymbolIdentity(source.Repository,source.Commit,source.Path,
        source.Assembly!,source.Type,source.Member,source.MemberKind,source.ParameterTypes,
        source.ReturnType,source.GenericArity,source.SourceDigest,source.SymbolDigest);
    var u64 = new HwBitVectorType(64);
    var u32 = new HwBitVectorType(32);
    var s32 = new HwBitVectorType(32,HwSignedness.Signed);
    var s64 = new HwBitVectorType(64,HwSignedness.Signed);
    HwPortContract[] ports =
    [
        new("lhs",HwPortDirection.Input,u64),
        new("rhs",HwPortDirection.Input,u64),
        new("result",HwPortDirection.Output,u64)
    ];
    var contract = new HwHardwareContract(binding.Hardware.SemanticId,
        HwModuleKind.Combinational,ports,new HwTimingContract(0,1));
    var closure = new HwSourceClosure(new string('c',64),
        [new string('d',64)], [new string('e',64)]);
    var resolution = new BindingResolutionResult(HwAdmissionVerdict.Admitted,
        binding,symbol,contract,[],closure);
    var target = new HwTargetDescription("portable","generic","circt",
        ToolchainDigest: HardwareBindingLockCodec.ComputeToolchainDigest(manifest));
    var locked = HardwareBindingLockCodec.Create(manifest,[resolution],target);
    Write(lockFile,HardwareBindingLockCodec.CanonicalJson(locked));

    var origin = new HwSourceOrigin(source.Repository,source.Commit,source.Path,
        source.Assembly!,source.Type,source.Member,source.SymbolDigest!,HwSourceRole.Primary);
    HwNode[] nodes =
    [
        new HwOperationNode("l32","trunc",["lhs"],u32),
        new HwOperationNode("r32","trunc",["rhs"],u32),
        new HwOperationNode("sum","add",["l32","r32"],u32),
        new HwOperationNode("signed","bitcast",["sum"],s32),
        new HwOperationNode("expanded","sext",["signed"],s64),
        new HwOperationNode("result64","bitcast",["expanded"],u64),
        new HwOutputDriveNode("drive","result","result64")
    ];
    var module = new HwModule("top","scalar_addw",ports,nodes,[],contract,origin);
    var design = new HwDesign("hwir/v0.1","top",[module],
        new HwToolchainIdentity("11.0.100-rc.2.26504.105","15.0","hwp-scalar-v1","circt"),[]);
    var validator = new ScalarCombinationalHardwareIrValidator();
    var admission = validator.Validate(design);
    Check(admission.Accepted && admission.Validated is not null,
        "fixture semantic admission");
    // Reproduce the current scalar validator's exact frozen canonical projection;
    // P03 must replace this duplication with its separately validated serializer.
    var hwirJson = JsonSerializer.Serialize(new
    {
        profile = "CircuitWeave/scalar-candidate/v1",
        design.SchemaVersion,design.TopModule,design.Toolchain,
        module.Id,module.Name,module.Origin,module.Contract,
        ports = module.Ports.OrderBy(p => p.Name,StringComparer.Ordinal).ToArray(),
        nodes = module.Nodes.OrderBy(n => n.Id,StringComparer.Ordinal).Select(n => n switch
        {
            HwConstantNode c => (object)new { kind = "const",c.Id,c.Type,c.BitPattern,c.Origin },
            HwOperationNode o => new { kind = "op",o.Id,o.Opcode,o.Operands,o.ResultType,
                o.Overflow,o.Faults,o.Origin },
            HwOutputDriveNode d => new { kind = "drive",d.Id,d.OutputPort,d.Value,d.Origin },
            _ => throw new InvalidOperationException("Unexpected node.")
        }).ToArray()
    });
    Write(hwirFile,hwirJson);
    Check(Sha(hwirJson)==admission.Validated!.CanonicalDigest,"canonical HWIR digest replay");
    Write(rtlFile, "module scalar_addw(input [63:0] lhs,rhs,output [63:0] result); " +
        "wire [31:0] low = lhs[31:0]+rhs[31:0]; " +
        "assign result = {{32{low[31]}},low}; endmodule\n");
    var pins = new[] { new VerificationRtlFile("candidate.sv",
        ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(rtlFile))) };
    static GoldenInputVector Input(string lhs,string rhs) =>
        new(new Dictionary<string,string> { ["lhs"]=lhs,["rhs"]=rhs });
    static GoldenOutputVector Output(string value) =>
        new(new Dictionary<string,string> { ["result"]=value });
    var vectors = new[]
    {
        Input("0x000000007fffffff","0x0000000000000001"),
        Input("0x0000000000000000","0x0000000000000001")
    };
    // Hand-checked independent fixture values, not computed by the RTL emitter.
    var pairs = new[]
    {
        new VerificationVectorPair(vectors[0],Output("0xffffffff80000000")),
        new VerificationVectorPair(vectors[1],Output("0x0000000000000001"))
    };
    var expectedPayload = JsonSerializer.Serialize(pairs);

    void MakeScript(string json)
    {
        // Output produced afresh by the independent subprocess adapter.
        Write(simFile,"#!/bin/sh\ncat >/dev/null\ncat > sim-output.json <<'CW_P06_PAYLOAD'\n" +
            json + "\nCW_P06_PAYLOAD\ncat sim-output.json\n");
    }
    VerificationToolPin Pin() => new(simFile,
        ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(simFile)),
        "p06-fixture-tool/v1",[],JsonSerializer.Serialize(new[] { simFile }));
    MakeScript(expectedPayload);
    VerificationMaterial Material(VerificationToolPin? tool = null) => new()
    {
        Manifest=manifest, Resolutions=[resolution],Target=target,
        SourceFile=sourceFile,LockFile=lockFile,HwirFile=hwirFile,
        OracleSourceFile=oracleFile,
        OracleSourceSha256=ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(oracleFile)),
        RtlFiles=pins,Vectors=vectors,SimulatorTool=tool??Pin()
    };
    // Only a deterministic in-memory fixture. It never launches shell/native tools
    // and cannot qualify RTL; native execution now requires CW-INT-11 ToolBridge.
    IIndependentRtlSimulator adapter = new ScriptFixtureSimulator(simFile);
    var golden = new TestOracle();
    var material = Material();

    // CW-INT-12: separately signed fixture attestations test the P06 receipt
    // adapters. This fixture key and fake proof are NEVER native oracle/formal proof.
    using (ECDsa issuer = ECDsa.Create(ECCurve.NamedCurves.nistP256))
    {
        var authRoot = Path.Combine(root, "independent-authority-fixtures");
        Directory.CreateDirectory(authRoot);
        var body = Encoding.UTF8.GetBytes("fixture independent proof bytes; no native solver invoked");
        var proofSha = ImmutableVerificationEvidence.Sha256(body);
        string Save(string filename, byte[] bytes)
        {
            var path = Path.Combine(authRoot, filename);
            File.WriteAllBytes(path, bytes);
            return path;
        }
        string Signed(string name, SignedVerificationAuthorityDocument unsigned)
        {
            var signature = issuer.SignData(unsigned.SigningBytes(), HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            return Save(name, (unsigned with
            { SignatureBase64 = Convert.ToBase64String(signature) }).CanonicalBytes());
        }

        var sourceSha = ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(sourceFile));
        var lockSha = ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(lockFile));
        var oracleSha = ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(oracleFile));
        var hwirSha = ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(hwirFile));
        var rtlSet = Sha(string.Concat(material.RtlFiles.OrderBy(x => x.RelativePath,
            StringComparer.Ordinal).Select(x => x.RelativePath + "\0" + x.Sha256 + "\n")));
        var targetSha = BindingResolutionDigests.Target(target);
        var oracleAssembly = golden.GetType().Assembly.Location;
        var oracleDocument = new SignedVerificationAuthorityDocument(
            SignedVerificationAuthorityDocument.Schema, "oracle-provenance",
            "p06-fixture-issuer", binding.BindingId, "oracle-provenance",
            sourceSha, binding.Source.SymbolDigest!, lockSha, oracleSha,
            hwirSha, rtlSet, targetSha, "", locked.ToolchainDigest,
            "", "", "", "", "exact-golden-method",
            null, proofSha,
            ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(oracleAssembly)),
            golden.GetType().AssemblyQualifiedName!, "");
        var pin = material.SimulatorTool!;
        var claimedOutput = Encoding.UTF8.GetBytes("fixture unsigned stage tool output");
        // The signed stage must reference an actual on-disk output file,
        // never an output-set digest created from a metadata-only claim.
        const string stageOutputName = "fixture-stage-proof.out";
        var stageOutput = Path.Combine(root, stageOutputName);
        var stageOutputBytes = Encoding.UTF8.GetBytes("fixture output; not a solver proof");
        File.WriteAllBytes(stageOutput, stageOutputBytes);
        var stageOutputSha = ImmutableVerificationEvidence.Sha256(stageOutputBytes);
        var stageArtifact = Sha(stageOutputName + "\0" + stageOutputSha + "\n");
        var fakeRun = new VerificationToolRun(pin.Sha256, pin.Version,
            pin.ExactCommandLine, 0, claimedOutput,
            ImmutableVerificationEvidence.Sha256(claimedOutput),
            [new VerificationRtlFile(stageOutputName, stageOutputSha)]);
        // The tool payload identity and the path-ordered output-set identity
        // are separate digest domains and must not be interchanged.
        Check(fakeRun.OutputSha256 != stageArtifact,
            "raw verifier payload SHA differs from ordered output artifact aggregate");
        Check(ImmutableVerificationEvidence.Sha256(claimedOutput) == fakeRun.OutputSha256 &&
              ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(stageOutput)) == stageOutputSha,
            "independently recomputed payload and output artifact identities match their own domains");
        var reorderedAggregate = Sha(stageOutputSha + "\0" + stageOutputName + "\n");
        Check(reorderedAggregate != stageArtifact,
            "swapping path and digest changes the ordered aggregate");
        var formalDocument = new SignedVerificationAuthorityDocument(
            SignedVerificationAuthorityDocument.Schema, "stage-attestation",
            "p06-fixture-issuer", binding.BindingId, "BoundedFormal",
            sourceSha, binding.Source.SymbolDigest!, lockSha, oracleSha,
            hwirSha, rtlSet, targetSha, pin.Sha256, locked.ToolchainDigest,
            pin.Version, pin.ExactCommandLine, fakeRun.OutputSha256,
            stageArtifact, "all-outputs", "exhaustive", proofSha, "", "", "");

        var oracleReceipt = Signed("oracle-receipt.json", oracleDocument);
        var formalReceipt = Signed("formal-receipt.json", formalDocument);
        var oracleProof = Save("oracle-proof.bin", body);
        var formalProof = Save("formal-proof.bin", body);
        var locations = new Dictionary<string, VerificationAuthorityFilePair>
        {
            ["oracle-provenance"] = new(oracleReceipt, oracleProof),
            ["BoundedFormal"] = new(formalReceipt, formalProof)
        };
        var signedGates = new SignedIndependentVerificationGates(
            issuer.ExportSubjectPublicKeyInfoPem(), "p06-fixture-issuer", locations, root);
        Check(await signedGates.VerifyAsync(golden, material, binding,
            CancellationToken.None) is not null,
            "signed fixture oracle receipt matches loaded assembly and symbol");
        Check(await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
            material, pin, fakeRun, stageArtifact, CancellationToken.None) is not null,
            "signed fixture formal stage receipt transport");
        Check(await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
            material, pin, fakeRun with { OutputSha256 = stageArtifact }, stageArtifact,
            CancellationToken.None) is null,
            "output-set aggregate cannot substitute for raw verifier payload SHA");
        Check(await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
            material, pin, fakeRun, fakeRun.OutputSha256, CancellationToken.None) is null &&
            await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
                material, pin, fakeRun, reorderedAggregate, CancellationToken.None) is null,
            "raw payload or swapped path/digest cannot substitute for the output-set aggregate");
        var checkedStage = await signedGates.VerifyAsync(
            VerificationStage.BoundedFormal, material, pin, fakeRun,
            stageArtifact, CancellationToken.None);
        Check(checkedStage is not null &&
            checkedStage.AuthorityEvidenceSha256 ==
                ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(formalReceipt)),
            "authority receipt digest must pin the actual signature-checked bytes");

        var withoutWorkspace = new SignedIndependentVerificationGates(
            issuer.ExportSubjectPublicKeyInfoPem(), "p06-fixture-issuer", locations);
        Check(await withoutWorkspace.VerifyAsync(golden, material, binding,
            CancellationToken.None) is null &&
            await withoutWorkspace.VerifyAsync(VerificationStage.BoundedFormal,
                material, pin, fakeRun, stageArtifact, CancellationToken.None) is null,
            "missing trusted workspace must block signed oracle and stage claims");

        // Exact RTL bytes must be checked, even when a valid signature, lock,
        // manifest and stale RTL file list still all match.
        var originalRtl = File.ReadAllBytes(rtlFile);
        try
        {
            File.WriteAllText(rtlFile, "tampered RTL after independently signed receipt");
            Check(await signedGates.VerifyAsync(golden, material, binding,
                CancellationToken.None) is null,
                "signed oracle must refuse mutated RTL parent bytes");
            Check(await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
                material, pin, fakeRun, stageArtifact, CancellationToken.None) is null,
                "signed formal stage must refuse mutated RTL parent bytes");
        }
        finally { File.WriteAllBytes(rtlFile, originalRtl); }

        var originalLock = File.ReadAllBytes(lockFile);
        try
        {
            File.WriteAllText(lockFile, "{\"changed\":true}");
            Check(await signedGates.VerifyAsync(golden, material, binding,
                CancellationToken.None) is null &&
                await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
                    material, pin, fakeRun, stageArtifact, CancellationToken.None) is null,
                "changed lock bytes invalidate signed oracle and stage proof");
        }
        finally { File.WriteAllBytes(lockFile, originalLock); }

        var wrongTarget = material with { Target = target with { Family = "changed" } };
        Check(await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
            wrongTarget, pin, fakeRun, stageArtifact, CancellationToken.None) is null,
            "changed target makes otherwise valid signed stage receipt stale");

        var originalStageOutput = File.ReadAllBytes(stageOutput);
        try
        {
            File.WriteAllText(stageOutput, "mutated output after independent signature");
            Check(await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
                material, pin, fakeRun, stageArtifact, CancellationToken.None) is null,
                "signed formal stage must refuse changed output artifact bytes");
        }
        finally { File.WriteAllBytes(stageOutput, originalStageOutput); }

        var missingOutput = fakeRun with { OutputArtifacts = [] };
        Check(await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
            material, pin, missingOutput, stageArtifact, CancellationToken.None) is null,
            "exit zero plus signed output SHA without actual files cannot attest");
        var reusedRtl = fakeRun with { OutputArtifacts = material.RtlFiles };
        Check(await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
            material, pin, reusedRtl, stageArtifact, CancellationToken.None) is null,
            "reused RTL input is not an independent tool output");

        var toolBefore = File.ReadAllBytes(simFile);
        try
        {
            File.WriteAllText(simFile, "changed executable after pinning");
            Check(await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
                material, pin, fakeRun, stageArtifact, CancellationToken.None) is null,
                "signed formal receipt refuses executable changed after tool pin");
        }
        finally { File.WriteAllBytes(simFile, toolBefore); }

        if (OperatingSystem.IsLinux())
        {
            var movedRtl = rtlFile + ".original";
            File.Move(rtlFile, movedRtl);
            try
            {
                File.CreateSymbolicLink(rtlFile, movedRtl);
                Check(await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
                    material, pin, fakeRun, stageArtifact, CancellationToken.None) is null,
                    "signed attestation refuses symlinked RTL even with identical bytes");
            }
            finally
            {
                File.Delete(rtlFile);
                File.Move(movedRtl, rtlFile);
            }
        }
        using (var canceledReceipt = new CancellationTokenSource())
        {
            canceledReceipt.Cancel();
            bool threw = false;
            try
            {
                await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
                    material, pin, fakeRun, stageArtifact, canceledReceipt.Token);
            }
            catch (OperationCanceledException) { threw = true; }
            Check(threw, "independent receipt verification respects cancellation");
        }

        Check(await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
            material, pin, fakeRun, stageArtifact, CancellationToken.None) is not null,
            "restored exact on-disk inputs remain compatible with signed fixture");

        var validOracleReceipt = File.ReadAllBytes(oracleReceipt);
        try
        {
            var forged = SignedVerificationAuthorityDocument.ParseCanonical(
                validOracleReceipt)! with { OracleAssemblyDigest = new string('f',64) };
            File.WriteAllBytes(oracleReceipt, forged.CanonicalBytes());
            Check(await signedGates.VerifyAsync(golden, material, binding,
                CancellationToken.None) is null,
                "modified loaded oracle assembly identity invalidates signature");
        }
        finally { File.WriteAllBytes(oracleReceipt, validOracleReceipt); }
        var validFormalReceipt = File.ReadAllBytes(formalReceipt);
        try
        {
            var forged = SignedVerificationAuthorityDocument.ParseCanonical(
                validFormalReceipt)! with { Scope = "wrong-target-scope" };
            File.WriteAllBytes(formalReceipt, forged.CanonicalBytes());
            Check(await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
                material, pin, fakeRun, stageArtifact, CancellationToken.None) is null,
                "scope mutation invalidates independent stage signature");
        }
        finally { File.WriteAllBytes(formalReceipt, validFormalReceipt); }
        using ECDsa forgedIssuer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var wrongAuthority = new SignedIndependentVerificationGates(
            forgedIssuer.ExportSubjectPublicKeyInfoPem(), "p06-fixture-issuer", locations, root);
        Check(await wrongAuthority.VerifyAsync(golden, material, binding,
            CancellationToken.None) is null, "fake signer key must be refused");
        var validProof = File.ReadAllBytes(formalProof);
        try
        {
            File.WriteAllBytes(formalProof, "PASS"u8.ToArray());
            Check(await signedGates.VerifyAsync(VerificationStage.BoundedFormal,
                material, pin, fakeRun, stageArtifact, CancellationToken.None) is null,
                "tool exit zero plus PASS without independently pinned proof refuses");
        }
        finally { File.WriteAllBytes(formalProof, validProof); }
        Console.WriteLine("CW-INT-12 P06 signed fixture receipts PASS: actual RTL/output " +
            "SHA replay, signature, oracle assembly, missing root, source/tool mutation, " +
            "fake key and bare PASS refusals; NO native solver proof.");
    }

    async Task<VerificationLadderResult> Run(VerificationMaterial m,
        IIndependentRtlSimulator? sim = null,
        IIndependentVerificationTool? formalTool = null,
        IIndependentStageAttestationGate? attestation = null,
        IHardwareRetireTraceComparator? retireComparer = null,
        IHardwareCycleTraceComparator? cycleComparer = null) =>
        await new HardwareVerificationLadder(new FixedMaterialProvider(m),golden,
            sim??adapter,formalTool,retireComparer,cycleComparer,attestation,
            new FixtureOracleGate(valid:true))
            .RunAsync(binding,admission.Validated!,root);

    var unqualifiedOracle = await new HardwareVerificationLadder(
        new FixedMaterialProvider(material), golden, adapter)
        .RunAsync(binding, admission.Validated!, root);
    Check(Stage(unqualifiedOracle,VerificationStage.GoldenVectors).Disposition ==
        VerificationDisposition.Blocked &&
        Stage(unqualifiedOracle,VerificationStage.GoldenVectors).DiagnosticCode ==
            "HWV0620",
        "matching oracle source file SHA is not sufficient to qualify injected code");
    var invalidOracle = await new HardwareVerificationLadder(
        new FixedMaterialProvider(material), golden, adapter,
        oracleProvenanceGate:new FixtureOracleGate(valid:false))
        .RunAsync(binding, admission.Validated!, root);
    Check(Stage(invalidOracle,VerificationStage.GoldenVectors).Disposition ==
        VerificationDisposition.Blocked,
        "oracle attestation with wrong source binding must be blocked");

    var first = await Run(material);
    Check(Stage(first,VerificationStage.SourceIdentity).Disposition==VerificationDisposition.Passed,
        "source/lock provenance stage");
    Check(Stage(first,VerificationStage.HardwareAdmission).Disposition==VerificationDisposition.Passed,
        "semantic HWIR admission stage");
    Check(Stage(first,VerificationStage.CanonicalHwir).Disposition==VerificationDisposition.Passed,
        "canonical bytes");
    Check(Stage(first,VerificationStage.GoldenVectors).Disposition==VerificationDisposition.Passed,
        "genuine Golden fixture evaluation");
    Check(Stage(first,VerificationStage.RtlSimulation).Disposition==VerificationDisposition.Passed,
        "unit-only simulator fixture with exact paired input: " +
        JsonSerializer.Serialize(Stage(first,VerificationStage.RtlSimulation)));
    Check(Stage(first,VerificationStage.BoundedFormal).Disposition==VerificationDisposition.Blocked &&
        Stage(first,VerificationStage.RtlEquivalence).Disposition==VerificationDisposition.Blocked &&
        first.Disposition==VerificationDisposition.Blocked,"formal/equivalence mandatory fail-closed");
    Check(first.Evidence.Count==Enum.GetValues<VerificationStage>().Length,"exact stage count");
    var frozen = ImmutableVerificationEvidence.Serialize(first);
    using (var document = JsonDocument.Parse(frozen))
        Check(document.RootElement.GetProperty("schemaVersion").GetString() ==
            "cw.verification.evidence/v2" &&
            document.RootElement.GetProperty("requiredStages").GetArrayLength() ==
                first.RequiredStages.Count,
            "versioned v2 evidence includes exact mandatory stage inventory");
    var evidencePath = Path.Combine(root, "immutable-evidence.json");
    var publishedSha = ImmutableVerificationEvidence.PublishNew(evidencePath, first);
    Check(publishedSha == ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(evidencePath)) &&
        File.ReadAllText(evidencePath) == frozen, "immutable JSON publication and replay");
    var refusedOverwrite = false;
    try { ImmutableVerificationEvidence.PublishNew(evidencePath, first); }
    catch (IOException) { refusedOverwrite = true; }
    Check(refusedOverwrite && File.ReadAllText(evidencePath) == frozen,
        "published immutable evidence cannot be overwritten");
    Check(first.Evidence.All(ImmutableVerificationEvidence.IsAuthenticId),"evidence id hashes");
    var second = await Run(material);
    Check(frozen==ImmutableVerificationEvidence.Serialize(second),"deterministic evidence replay");
    var inconsistent = false;
    try { _ = ImmutableVerificationEvidence.Serialize(first with
        { Disposition = VerificationDisposition.Passed }); }
    catch (InvalidOperationException ex) when (ex.Message.Contains("HWV0617"))
    { inconsistent = true; }
    Check(inconsistent, "forged terminal PASS with mandatory blocked must refuse");
    inconsistent = false;
    try { _ = ImmutableVerificationEvidence.Serialize(first with
        { RequiredStages = [] }); }
    catch (InvalidOperationException ex) when (ex.Message.Contains("HWV0617"))
    { inconsistent = true; }
    Check(inconsistent, "missing mandatory stage declaration must refuse");
    Check(first.RequiredStages.Contains(VerificationStage.BoundedFormal) &&
        first.RequiredStages.Contains(VerificationStage.RtlEquivalence),
        "complete exact mandatory stage snapshot");
    var altered = first.Evidence[0] with { RtlDigest = new string('f',64) };
    Check(!ImmutableVerificationEvidence.IsAuthenticId(altered),
        "tampered immutable evidence must invalidate its identity");
    var originalSource = File.ReadAllText(sourceFile);
    var racy = await Run(material,new MutatingSimulator(adapter,sourceFile));
    Check(Stage(racy,VerificationStage.SourceIdentity).Disposition==
        VerificationDisposition.Blocked &&
        Stage(racy,VerificationStage.SourceIdentity).DiagnosticCode=="HWV0618",
        "source mutation during tool execution must invalidate provenance");
    Check(Stage(racy,VerificationStage.RtlSimulation).Disposition ==
        VerificationDisposition.Blocked &&
        Stage(racy,VerificationStage.RtlSimulation).DiagnosticCode == "HWV1014" &&
        Stage(racy,VerificationStage.GoldenVectors).Disposition ==
        VerificationDisposition.Blocked &&
        racy.Evidence.All(e => e.Disposition != VerificationDisposition.Passed),
        "mutated source must revoke simulator and Golden PASS, not only SourceIdentity");
    Write(sourceFile,originalSource);
    Check(!string.IsNullOrEmpty(Stage(first,VerificationStage.RtlSimulation).InputSha256) &&
        !string.IsNullOrEmpty(Stage(first,VerificationStage.RtlSimulation).OutputSha256) &&
        !string.IsNullOrEmpty(Stage(first,VerificationStage.RtlSimulation).ToolVersion) &&
        ImmutableVerificationEvidence.IsSha256(
            Stage(first,VerificationStage.RtlSimulation).ToolBinarySha256),
        "tool/inputs/outputs provenance");

    async Task BlockedMutation(string path,string content,VerificationStage stage)
    {
        var old = File.ReadAllText(path);
        Write(path,content);
        var result = await Run(material);
        Check(Stage(result,stage).Disposition==VerificationDisposition.Blocked &&
            result.Disposition!=VerificationDisposition.Passed,
            "stale mutation must block "+stage);
        Write(path,old);
    }
    await BlockedMutation(sourceFile,"tampered source",VerificationStage.SourceIdentity);
    await BlockedMutation(lockFile,"{}",VerificationStage.SourceIdentity);
    await BlockedMutation(lockFile,new string('a',4*1024*1024+1),
        VerificationStage.SourceIdentity);
    await BlockedMutation(hwirFile,"stale hwir",VerificationStage.CanonicalHwir);
    await BlockedMutation(rtlFile,"mutated RTL",VerificationStage.RtlSimulation);
    var staleTarget = material with { Target = target with { Family = "changed" } };
    Check(Stage(await Run(staleTarget),VerificationStage.SourceIdentity)
        .Disposition==VerificationDisposition.Blocked,"target mutation");
    var malformedBitWidth = material with
    {
        Vectors = [Input("0x1", "0x0000000000000001")]
    };
    Check(Stage(await Run(malformedBitWidth),VerificationStage.GoldenVectors)
        .Disposition == VerificationDisposition.Blocked,
        "noncanonical input bit width must refuse even when scalar values could agree");
    var changedArgv = material with { SimulatorTool = material.SimulatorTool! with
        { Arguments=["--unexpected"] } };
    Check(Stage(await Run(changedArgv),VerificationStage.RtlSimulation)
        .Disposition==VerificationDisposition.Blocked,"command mutation");
    var changedTool = material with { SimulatorTool = material.SimulatorTool! with
        { Sha256 = new string('a',64) } };
    Check(Stage(await Run(changedTool),VerificationStage.RtlSimulation)
        .Disposition==VerificationDisposition.Blocked,"tool mutation");
    var oldScript = File.ReadAllText(simFile);
    Write(simFile, "#!/bin/sh\ncat >/dev/null\nprintf 'ééé' >&2\nexit 7\n");
    var unicodeFailure = await Run(Material());
    Check(Stage(unicodeFailure,VerificationStage.RtlSimulation).Disposition ==
        VerificationDisposition.Blocked &&
        Stage(unicodeFailure,VerificationStage.RtlSimulation).FailureReason is { } message &&
        message.Contains("exited 7: ééé", StringComparison.Ordinal),
        "UTF-8 stderr tool failure must preserve diagnostic, not slice by bytes");
    Write(simFile,oldScript);
    var reusedRtlOutput = await Run(material,new InputReplaySimulator(expectedPayload));
    Check(Stage(reusedRtlOutput,VerificationStage.RtlSimulation).Disposition ==
        VerificationDisposition.Blocked &&
        Stage(reusedRtlOutput,VerificationStage.RtlSimulation).DiagnosticCode == "HWV0608",
        "RTL input bytes may not be falsely reused as a simulator output artifact");
    var duplicateRtlOutput = await Run(material,new InputAliasSimulator(expectedPayload));
    Check(Stage(duplicateRtlOutput,VerificationStage.RtlSimulation).Disposition ==
        VerificationDisposition.Blocked &&
        Stage(duplicateRtlOutput,VerificationStage.RtlSimulation).DiagnosticCode == "HWV0608",
        "content-identical aliased RTL input cannot count as independent tool output");
    var badPayload = await Run(material,new EmptySimulator());
    Check(Stage(badPayload,VerificationStage.RtlSimulation).Disposition==
        VerificationDisposition.Blocked,"empty and forged simulator evidence");
    var formalScope = new VerificationRequirement(
        VerificationStage.BoundedFormal, true, "exhaustive", "all-outputs");
    var claimedProof = material with
    {
        Requirements = [formalScope],
        StageTools = new Dictionary<VerificationStage, VerificationToolPin>
        { [VerificationStage.BoundedFormal] = Pin() }
    };
    var forgedProofTool = new ForgedProofTool(binding.BindingId,
        admission.Validated!.CanonicalDigest,
        Sha("candidate.sv\0" + pins[0].Sha256 + "\n"), locked.TargetDigest);
    var uncheckedProof = await Run(claimedProof,formalTool:forgedProofTool);
    Check(Stage(uncheckedProof,VerificationStage.BoundedFormal).Disposition ==
        VerificationDisposition.Blocked &&
        Stage(uncheckedProof,VerificationStage.BoundedFormal).DiagnosticCode == "HWV0619",
        "pinned executable self-reported proven is not independent proof: " +
        JsonSerializer.Serialize(Stage(uncheckedProof,VerificationStage.BoundedFormal)));
    var bogusAuthority = await Run(claimedProof,formalTool:forgedProofTool,
        attestation:new FixtureProofGate(valid:false));
    Check(Stage(bogusAuthority,VerificationStage.BoundedFormal).Disposition ==
        VerificationDisposition.Blocked,
        "attestation mismatched proof artifact must block");
    var approvedFixture = await Run(claimedProof,formalTool:forgedProofTool,
        attestation:new FixtureProofGate(valid:true));
    Check(Stage(approvedFixture,VerificationStage.BoundedFormal).Disposition ==
        VerificationDisposition.Passed &&
        Stage(approvedFixture,VerificationStage.BoundedFormal).AuthorityId ==
            "p06-fixture-attestation-only" &&
        approvedFixture.Disposition == VerificationDisposition.Blocked,
        "explicit authority gate handshake only; RTL equivalence still mandatory blocked");

    var mandatoryTrace = material with { Requirements =
        [new VerificationRequirement(VerificationStage.RetireTraceEquivalence,true,null,null)] };
    Check(Stage(await Run(mandatoryTrace),VerificationStage.RetireTraceEquivalence)
        .Disposition==VerificationDisposition.Blocked,"missing mandatory trace stage");

    // An independently pinned but wrong sign extension must FAIL comparison,
    // rather than be accepted merely because process exited zero.
    MakeScript(expectedPayload.Replace("0xffffffff80000000","0x0000000080000000",
        StringComparison.Ordinal));
    var wrongSign = await Run(Material());
    Check(Stage(wrongSign,VerificationStage.RtlSimulation).Disposition==
        VerificationDisposition.Failed && wrongSign.Disposition==VerificationDisposition.Failed,
        "injected sign-extension error must fail terminal outcome");

    // Scalar INT-11 synthetic trace mutations (NOT native tool receipts).
    // These exercise the P06 independent ordered comparator and fail-closed scope.
    async Task AssertVectorMutation(string name, string payload,
        VerificationDisposition disposition)
    {
        MakeScript(payload);
        var result = await Run(Material());
        Check(Stage(result,VerificationStage.RtlSimulation).Disposition==disposition &&
            result.Disposition!=VerificationDisposition.Passed,
            "unit-only " + name + " mutation must be rejected");
    }
    await AssertVectorMutation("width", expectedPayload.Replace(
        "0xffffffff80000000", "0x80000000", StringComparison.Ordinal),
        VerificationDisposition.Failed);
    await AssertVectorMutation("overflow", expectedPayload.Replace(
        "0xffffffff80000000", "0xffffffff7fffffff", StringComparison.Ordinal),
        VerificationDisposition.Failed);
    await AssertVectorMutation("latency/index", JsonSerializer.Serialize(new[]
    {
        new VerificationVectorPair(vectors[0],Output("0x0000000000000001")),
        new VerificationVectorPair(vectors[1],Output("0xffffffff80000000"))
    }), VerificationDisposition.Failed);
    await AssertVectorMutation("missing vector", JsonSerializer.Serialize(new[] { pairs[0] }),
        VerificationDisposition.Blocked);
    await AssertVectorMutation("fake PASS JSON", "{\"verdict\":\"PASS\"}",
        VerificationDisposition.Blocked);


    var effects = new[] { new RetireMemoryEffect(0,"write","0x1000",32,"0x0000007f") };
    RetireTraceEvent Retire(long seq,int ctx,int lane) => new(seq,ctx,0x100,0x13,
        "scalar","x1=0x7f","write[0x1000]=0x7f","none")
    { Lane=lane,Destination="x1",OrderedMemoryEffects=effects };
    var retire = new OrderedRetireTraceComparator();
    Check(retire.Compare([Retire(1,0,6)],[Retire(1,0,6)]).Disposition==
        VerificationDisposition.Passed,"retire ordered positive");
    Check(retire.Compare([Retire(1,0,6)],[Retire(1,1,6)]).Disposition==
        VerificationDisposition.Failed,"SMT context mismatch");
    Check(retire.Compare([Retire(1,0,6)],[Retire(1,0,7)]).Disposition==
        VerificationDisposition.Failed,"lane mismatch");
    Check(retire.Compare([Retire(1,0,6),Retire(2,1,2)],
        [Retire(2,1,2),Retire(1,0,6)]).Disposition==
        VerificationDisposition.Blocked,"trace order refusal");
    Check(retire.Compare([Retire(1,0,6)],[Retire(1,0,6) with
        { OrderedMemoryEffects = [effects[0] with { Value="0x00000080" }] }]).Disposition==
        VerificationDisposition.Failed,"memory value mismatch");
    var clock = new ClockedCycleTraceComparator();
    CycleTraceEvent Cycle(long n,string domain) => new(n,domain,
        new Dictionary<string,string> { ["enable"]="1",["q"]=n.ToString() });
    Check(clock.Compare([Cycle(0,"clk"),Cycle(1,"clk")],
        [Cycle(0,"clk"),Cycle(1,"clk")]).Disposition==VerificationDisposition.Passed,
        "clocked exact cycle positive");
    Check(clock.Compare([Cycle(0,"clk")],[Cycle(0,"other")]).Disposition==
        VerificationDisposition.Failed,"clock domain mismatch");
    Check(clock.Compare([Cycle(1,"clk"),Cycle(0,"clk")],
        [Cycle(0,"clk"),Cycle(1,"clk")]).Disposition==VerificationDisposition.Blocked,
        "nonmonotone cycle refusal");
    MakeScript(expectedPayload);
    var dishonestRetire = Material() with
    {
        GoldenRetire = [Retire(1,0,6)],
        RtlRetire = [Retire(1,1,6)],
        Requirements = [new VerificationRequirement(
            VerificationStage.RetireTraceEquivalence,true,null,null)]
    };
    var refusedRetire = await Run(dishonestRetire,
        retireComparer:new ForgedRetireComparator());
    Check(Stage(refusedRetire,VerificationStage.RetireTraceEquivalence).Disposition ==
        VerificationDisposition.Blocked &&
        Stage(refusedRetire,VerificationStage.RetireTraceEquivalence).DiagnosticCode ==
            "HWV0617", "injected false retire PASS must refuse");
    var dishonestCycle = Material() with
    {
        GoldenCycles = [Cycle(0,"clk")],
        RtlCycles = [Cycle(0,"forged")],
        Requirements = [new VerificationRequirement(
            VerificationStage.CycleEquivalence,true,null,null)]
    };
    var refusedCycles = await Run(dishonestCycle,
        cycleComparer:new ForgedCycleComparator());
    Check(Stage(refusedCycles,VerificationStage.CycleEquivalence).Disposition ==
        VerificationDisposition.Blocked &&
        Stage(refusedCycles,VerificationStage.CycleEquivalence).DiagnosticCode ==
            "HWV0617", "injected false cycle PASS must refuse");
    // CW-INT-10: actual session-owned byte capture; no Golden/RTL proof fixtures are
    // promoted by the new provider. Fake PE/PDB must never qualify an oracle.
    var fakePdb = Path.Combine(root, "oracle-fake.pdb");
    Write(fakePdb, "not a portable PDB; MUST NOT be accepted as source proof");
    string FileSha(string file) =>
        ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(file));
    var realClosure = new HwSourceClosure(FileSha(oracleFile),
        [FileSha(sourceFile)], [FileSha(hwirFile)]);
    var capturedResolution = resolution with { OwnedSourceClosure = realClosure };
    var currentLock = Path.Combine(root, "cw-int10.binding.lock.json");
    Write(currentLock, HardwareBindingLockCodec.CanonicalJson(
        HardwareBindingLockCodec.Create(manifest, [capturedResolution], target)));
    var captureDescription = new VerificationSessionCapture
    {
        WorkspaceRoot = root,
        Manifest = manifest,
        Resolutions = [capturedResolution],
        Target = target,
        SourceFile = sourceFile,
        LockFile = currentLock,
        HwirFile = hwirFile,
        OracleSourceFile = sourceFile,
        OraclePdbFile = fakePdb,
        RtlRelativePaths = ["candidate.sv"],
        ClosureFilesBySha256 = new Dictionary<string,string>
        {
            [FileSha(oracleFile)] = oracleFile,
            [FileSha(sourceFile)] = sourceFile,
            [FileSha(hwirFile)] = hwirFile
        },
        SimulatorTool = Pin()
    };
    var sessionProvider = new FrozenSessionVerificationMaterialProvider(captureDescription);
    var captured = (await sessionProvider.CaptureAsync(binding, admission.Validated!, root,
        CancellationToken.None))!;
    Check(captured.OriginalInputPins.Count >= 6 && captured.FrozenInputPins.Count >= 9 &&
        captured.Vectors.Count == 22 && captured.FrozenRtlDirectory is not null &&
        captured.ExpectedVectorPayloadSha256 ==
            ImmutableVerificationEvidence.HashText(JsonSerializer.Serialize(captured.Vectors)),
        "CW-INT-10 frozen source/lock/HWIR/closure/PDB/RTL/vector/tool byte captures");
    Check(captured.Vectors[4].Inputs["lhs"] == "0x000000007fffffff" &&
        captured.Vectors[4].Inputs["rhs"] == "0x0000000000000001",
        "CW-INT-10 independent sign overflow edge retained");
    // CW-INT-11 S6: producer/consumer handshake. The source-qualified metadata
    // envelope stays intact, while native scalar transport receives a separate
    // exact vector-array snapshot under the owned frozen RTL workspace.
    Check(captured.FrozenRtlDirectory is not null &&
        captured.VectorFileRelativePath ==
            FrozenSessionVerificationMaterialProvider.ScalarTransportVectorsPath,
        "CW-INT-11 frozen vector path is explicit and versioned");
    string frozenVectorPath = Path.Combine(captured.FrozenRtlDirectory!,
        captured.VectorFileRelativePath!);
    string frozenVectorText = JsonSerializer.Serialize(captured.Vectors);
    string frozenVectorSha = ImmutableVerificationEvidence.HashText(frozenVectorText);
    Check(File.ReadAllText(frozenVectorPath) == frozenVectorText &&
        captured.ExpectedVectorPayloadSha256 == frozenVectorSha &&
        captured.FrozenInputPins.Any(pin =>
            pin.AbsolutePath == Path.GetFullPath(frozenVectorPath) &&
            pin.Sha256 == frozenVectorSha) &&
        FileSha(sourceFile) == binding.Source.SourceDigest,
        "CW-INT-11 vector array is exact, independently pinned and outside Golden");
    string legacyVectorManifest = Path.Combine(
        Path.GetDirectoryName(captured.FrozenRtlDirectory!)!, "vectors.v1.json");
    Check(File.Exists(legacyVectorManifest) &&
        File.ReadAllText(legacyVectorManifest).Contains(
            FrozenSessionVerificationMaterialProvider.VectorSchema,
            StringComparison.Ordinal),
        "CW-INT-10 versioned vector envelope remains available and unchanged");

    var addOracle = new PinnedAddWordOracle();
    var wrap = await addOracle.EvaluateAsync(binding, captured.Vectors[4]);
    Check(wrap.Outputs["result"] == "0xffffffff80000000",
        "CW-INT-10 wrap32 and sign extension independent reference");
    var ignoredHigh = await addOracle.EvaluateAsync(binding, captured.Vectors[9]);
    Check(ignoredHigh.Outputs["result"] == "0x0000000000000001",
        "CW-INT-10 high half ignored by 32-bit AddWord");
    var badSelector = binding with { Source = binding.Source with
        { ParameterTypes = ["System.Int64", "System.UInt64"] } };
    bool invalidSelected = false;
    try { await addOracle.EvaluateAsync(badSelector, captured.Vectors[0]); }
    catch (VerificationRefusal ex) when (ex.Code == "HWV1011") { invalidSelected = true; }
    Check(invalidSelected, "CW-INT-10 wrong selected overload refused");

    var secureGate = new PinnedAddWordOracleProvenanceGate();
    Check(await secureGate.VerifyAsync(addOracle,captured,binding,CancellationToken.None) is null,
        "CW-INT-10 invalid PE/PDB cannot grant source-mapped oracle");
    Check(await secureGate.VerifyAsync(new TestOracle(),captured,binding,
        CancellationToken.None) is null,
        "CW-INT-10 arbitrary in-process delegate cannot acquire attestation");
    var hostileOracle = new UntrustedGoldenOracleTripwire();
    Check(await secureGate.VerifyAsync(hostileOracle,captured,binding,CancellationToken.None)
        is null && hostileOracle.EvaluationCount == 0,
        "CW-INT-10 unsafe in-process oracle refused without executing delegate");

    // On platforms that allow symbolic-link creation, a linked Golden input is
    // refused even though it resolves to an existing byte-identical target.
    string linkedSource = Path.Combine(root, "cw-int10-linked-source.cs");
    try
    {
        File.CreateSymbolicLink(linkedSource, sourceFile);
        bool linkedRefused = false;
        try
        {
            await new FrozenSessionVerificationMaterialProvider(captureDescription with
            { SourceFile = linkedSource })
                .CaptureAsync(binding, admission.Validated!, root, CancellationToken.None);
        }
        catch (VerificationRefusal ex) when (ex.Code == "HWV1002")
        { linkedRefused = true; }
        Check(linkedRefused, "CW-INT-10 symbolic-link source refused");
    }
    catch (UnauthorizedAccessException)
    {
        Console.WriteLine("CW-INT-10 symlink negative NOT RUN: OS privilege denied.");
    }
    catch (PlatformNotSupportedException)
    {
        Console.WriteLine("CW-INT-10 symlink negative NOT RUN: unsupported filesystem.");
    }
    catch (IOException)
    {
        Console.WriteLine("CW-INT-10 symlink negative NOT RUN: OS denied or filesystem refused link creation.");
    }
    finally { if (File.Exists(linkedSource)) File.Delete(linkedSource); }

    // Regression: the leaf is an ordinary file, but a parent directory is a
    // symlink to another location. Matching hashes cannot authorize this path.
    string trueParent = Path.Combine(root, "cw-int10-parent-real");
    string linkedParent = Path.Combine(root, "cw-int10-parent-link");
    Directory.CreateDirectory(trueParent);
    File.Copy(sourceFile, Path.Combine(trueParent, "frozen.cs"));
    try
    {
        Directory.CreateSymbolicLink(linkedParent, trueParent);
        var linkedAncestorMaterial = Material() with
        {
            SourceFile = Path.Combine(linkedParent, "frozen.cs")
        };
        var linkedAncestorResult = await Run(linkedAncestorMaterial);
        Check(Stage(linkedAncestorResult,VerificationStage.SourceIdentity).Disposition ==
            VerificationDisposition.Blocked &&
            Stage(linkedAncestorResult,VerificationStage.SourceIdentity).DiagnosticCode ==
                "HWV0603",
            "CW-INT-10 linked ancestor refused even with matching file SHA");
    }
    catch (UnauthorizedAccessException)
    {
        Console.WriteLine("CW-INT-10 symlink ancestor NOT RUN: OS privilege denied.");
    }
    catch (PlatformNotSupportedException)
    {
        Console.WriteLine("CW-INT-10 symlink ancestor NOT RUN: unsupported filesystem.");
    }
    catch (IOException)
    {
        Console.WriteLine("CW-INT-10 symlink ancestor NOT RUN: OS denied or filesystem refused link creation.");
    }
    finally
    {
        if (Directory.Exists(linkedParent)) Directory.Delete(linkedParent);
        Directory.Delete(trueParent, recursive:true);
    }


    var badVectors = captured with { Vectors = captured.Vectors.Take(2).ToArray() };
    var cutResult = await new HardwareVerificationLadder(
        new FixedMaterialProvider(badVectors), addOracle,
        oracleProvenanceGate:secureGate)
        .RunAsync(binding, admission.Validated!, root);
    Check(Stage(cutResult,VerificationStage.GoldenVectors).DiagnosticCode == "HWV1012",
        "CW-INT-10 shortened vector selection refused");
    var reversed = captured with { Vectors = captured.Vectors.Reverse().ToArray() };
    var reorderResult = await new HardwareVerificationLadder(
        new FixedMaterialProvider(reversed), addOracle,
        oracleProvenanceGate:secureGate)
        .RunAsync(binding, admission.Validated!, root);
    Check(Stage(reorderResult,VerificationStage.GoldenVectors).DiagnosticCode == "HWV1012",
        "CW-INT-10 nondeterministic vector ordering refused");
    // Even if a malicious DTO supplies a new self-consistent SHA for shortened
    // stimuli, the frozen v1 catalogue must be independently regenerated.
    var forgedDigest = badVectors with
    {
        ExpectedVectorPayloadSha256 = ImmutableVerificationEvidence.HashText(
            JsonSerializer.Serialize(badVectors.Vectors))
    };
    var forgedSetResult = await new HardwareVerificationLadder(
        new FixedMaterialProvider(forgedDigest), addOracle,
        oracleProvenanceGate:secureGate)
        .RunAsync(binding, admission.Validated!, root);
    Check(Stage(forgedSetResult,VerificationStage.GoldenVectors).DiagnosticCode == "HWV1012",
        "CW-INT-10 self-consistent forged shortened vector SHA refused");
    var missingSnapshotPin = captured with
    {
        FrozenInputPins = captured.FrozenInputPins.Where(pin =>
            pin.AbsolutePath != captured.HwirFile).ToArray()
    };
    var missingPinResult = await new HardwareVerificationLadder(
        new FixedMaterialProvider(missingSnapshotPin), addOracle,
        oracleProvenanceGate:secureGate)
        .RunAsync(binding, admission.Validated!, root);
    Check(Stage(missingPinResult,VerificationStage.SourceIdentity).DiagnosticCode ==
        "HWV1013",
        "CW-INT-10 captured HWIR must appear in complete frozen pin inventory");

    var sourceAsOriginal = captured with
    {
        OriginalInputPins = captured.FrozenInputPins
    };
    var spoofedInputResult = await new HardwareVerificationLadder(
        new FixedMaterialProvider(sourceAsOriginal), addOracle,
        oracleProvenanceGate:secureGate)
        .RunAsync(binding, admission.Validated!, root);
    Check(Stage(spoofedInputResult,VerificationStage.SourceIdentity).DiagnosticCode ==
        "HWV1013",
        "CW-INT-10 caller cannot alias original inputs into frozen workspace");


    // Fixture-only replay: generate exact 22 paired outputs, then modify the
    // ORIGINAL source during simulator transport. No native EDA is invoked.
    var frozenMutationSimulator = new FrozenMutationFixtureSimulator(binding, sourceFile);
    var frozenRacy = await new HardwareVerificationLadder(
        new FixedMaterialProvider(captured), golden, frozenMutationSimulator,
        oracleProvenanceGate:new FixtureOracleGate(valid:true))
        .RunAsync(binding, admission.Validated!, root);
    Check(frozenMutationSimulator.CallCount == 1 &&
        Stage(frozenRacy,VerificationStage.RtlSimulation).Disposition ==
            VerificationDisposition.Blocked &&
        Stage(frozenRacy,VerificationStage.RtlSimulation).DiagnosticCode == "HWV1014" &&
        Stage(frozenRacy,VerificationStage.HardwareAdmission).Disposition ==
            VerificationDisposition.Blocked &&
        frozenRacy.Evidence.All(e => e.Disposition != VerificationDisposition.Passed),
        "CW-INT-10 post-run source mutation revokes all dependent fixture stage receipts");
    Write(sourceFile,File.ReadAllText(captured.SourceFile));
    Check(FileSha(sourceFile) == binding.Source.SourceDigest,
        "CW-INT-10 original source byte hash restored after race fixture");
    // The source stays untouched, but a later trace comparer modifies the
    // previously captured simulator output. Its PASS receipt must be revoked.
    var neutralSim = new FrozenMutationFixtureSimulator(binding, null);
    string priorOutput = Path.Combine(captured.FrozenRtlDirectory!,
        "cw-int10-mutation-fixture.json");
    var cycleForReplay = new CycleTraceEvent(0, "clk",
        new Dictionary<string,string> { ["enable"] = "1", ["q"] = "0" });
    var outputRaceMaterial = captured with
    {
        GoldenCycles = [cycleForReplay], RtlCycles = [cycleForReplay]
    };
    var tamperedOutput = await new HardwareVerificationLadder(
        new FixedMaterialProvider(outputRaceMaterial), golden, neutralSim,
        cycleComparator:new OutputTamperingCycleComparator(priorOutput),
        oracleProvenanceGate:new FixtureOracleGate(valid:true))
        .RunAsync(binding, admission.Validated!, root);
    Check(neutralSim.CallCount == 1 &&
        Stage(tamperedOutput,VerificationStage.RtlSimulation).Disposition ==
            VerificationDisposition.Blocked &&
        Stage(tamperedOutput,VerificationStage.RtlSimulation).DiagnosticCode ==
            "HWV0618" &&
        Stage(tamperedOutput,VerificationStage.CycleEquivalence).Disposition ==
            VerificationDisposition.Blocked &&
        tamperedOutput.Evidence.All(e => e.Disposition != VerificationDisposition.Passed),
        "CW-INT-10 modified tool output invalidates simulation and downstream receipts");


    var snapshotResult = await new HardwareVerificationLadder(
        new FixedMaterialProvider(captured), addOracle,
        oracleProvenanceGate:secureGate)
        .RunAsync(binding, admission.Validated!, root);
    Check(Stage(snapshotResult,VerificationStage.SourceIdentity).Disposition ==
        VerificationDisposition.Passed &&
        Stage(snapshotResult,VerificationStage.GoldenVectors).Disposition ==
        VerificationDisposition.Blocked && snapshotResult.Disposition ==
        VerificationDisposition.Blocked,
        "CW-INT-10 real frozen inputs do not invent independent Golden runtime proof");
    // Mutation after the frozen input SHA was captured must demote the stage:
    // a valid in-memory list cannot excuse missing or changed on-disk stimuli.
    byte[] originalVectorBytes = File.ReadAllBytes(frozenVectorPath);
    try
    {
        Write(frozenVectorPath, "[]");
        var changedStimulus = await new HardwareVerificationLadder(
            new FixedMaterialProvider(captured), addOracle,
            oracleProvenanceGate:secureGate)
            .RunAsync(binding, admission.Validated!, root);
        Check(Stage(changedStimulus,VerificationStage.SourceIdentity)
                .DiagnosticCode == "HWV1012" &&
            Stage(changedStimulus,VerificationStage.GoldenVectors)
                .Disposition == VerificationDisposition.Blocked &&
            changedStimulus.Disposition == VerificationDisposition.Blocked,
            "CW-INT-11 changed frozen vector bytes invalidate evidence, no fake PASS");
    }
    finally { File.WriteAllBytes(frozenVectorPath, originalVectorBytes); }
    Check(FileSha(frozenVectorPath) == frozenVectorSha,
        "CW-INT-11 frozen vector fixture restored to original byte pin");

    string originalBytes = File.ReadAllText(sourceFile);
    File.AppendAllText(sourceFile, "// source mutation after frozen capture");
    var mutatedOriginal = await new HardwareVerificationLadder(
        new FixedMaterialProvider(captured), addOracle,
        oracleProvenanceGate:secureGate)
        .RunAsync(binding, admission.Validated!, root);
    Check(Stage(mutatedOriginal,VerificationStage.SourceIdentity).DiagnosticCode ==
        "HWV1012", "CW-INT-10 changed original Golden bytes invalidate replay");
    Write(sourceFile,originalBytes);
    Check(FileSha(sourceFile) == binding.Source.SourceDigest,
        "CW-INT-10 fixture source restored byte-for-byte");

    var staleSessionLock = Path.Combine(root, "cw-int10-stale-lock.json");
    Write(staleSessionLock, "{}");
    bool blockedStaleLock = false;
    try
    {
        await new FrozenSessionVerificationMaterialProvider(captureDescription with
        { LockFile = staleSessionLock })
            .CaptureAsync(binding, admission.Validated!, root, CancellationToken.None);
    }
    catch (Exception) { blockedStaleLock = true; }
    Check(blockedStaleLock, "CW-INT-10 stale/invalid lock refused before capture");

    using (var alreadyCancelled = new CancellationTokenSource())
    {
        alreadyCancelled.Cancel();
        bool cancelled = false;
        try { await addOracle.EvaluateAsync(binding, captured.Vectors[0],
            alreadyCancelled.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled, "CW-INT-10 oracle cancellation propagates");
    }
    // Actual Golden runtime, native simulator/formal, physical signoff: NOT RUN.
    Check(Stage(await new HardwareVerificationLadder().RunAsync(binding,
        admission.Validated!,root),VerificationStage.BoundedFormal).Disposition==
        VerificationDisposition.Blocked,"parameterless ladder never succeeds");
    Console.WriteLine("P06 UNIT PASS: source/lock/HWIR fixture, raw/hash pairing, replay, " +
        "stale/mutated provenance, sign-extension, ordered SMT/memory retire, cycles; " +
        "NATIVE/FORMAL NOT RUN => BLOCKED. Not independent RTL qualification.");
}
finally
{
    Directory.Delete(root,recursive:true);
}

/// <summary>Fixture-only transport; no native simulator or proof authority.</summary>
sealed class FrozenMutationFixtureSimulator(HardwareBindingEntry binding, string? originalSource)
    : IIndependentRtlSimulator
{
    public int CallCount { get; private set; }

    public async Task<VerificationToolRun> RunAsync(VerificationMaterial material,
        string rtlRoot, CancellationToken ct)
    {
        CallCount++;
        var oracle = new TestOracle();
        var pairs = new List<VerificationVectorPair>();
        foreach (GoldenInputVector vector in material.Vectors)
            pairs.Add(new VerificationVectorPair(vector,
                await oracle.EvaluateAsync(binding, vector, ct)));
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(pairs);
        string output = "cw-int10-mutation-fixture.json";
        string file = Path.Combine(rtlRoot, output);
        File.WriteAllBytes(file, payload);
        string sha = ImmutableVerificationEvidence.Sha256(payload);
        if (originalSource is not null)
            File.AppendAllText(originalSource, "// mutated by fixture simulator");
        VerificationToolPin pin = material.SimulatorTool!;
        return new VerificationToolRun(pin.Sha256, pin.Version, pin.ExactCommandLine,
            0, payload, sha, [new VerificationRtlFile(output, sha)]);
    }
}

/// <summary>Fixture-only side effect after simulator output was digested.</summary>
sealed class OutputTamperingCycleComparator(string path) : IHardwareCycleTraceComparator
{
    public VerificationEvidence Compare(IReadOnlyList<CycleTraceEvent> golden,
        IReadOnlyList<CycleTraceEvent> rtl)
    {
        File.AppendAllText(path, "tampered after simulator evidence");
        return new ClockedCycleTraceComparator().Compare(golden, rtl);
    }
}

sealed class UntrustedGoldenOracleTripwire : IGoldenHardwareOracle
{
    public int EvaluationCount { get; private set; }

    public Task<GoldenOutputVector> EvaluateAsync(HardwareBindingEntry binding,
        GoldenInputVector vector, CancellationToken ct)
    {
        EvaluationCount++;
        throw new InvalidOperationException(
            "Tripwire: untrusted injected delegate must never execute.");
    }
}


 // Fixture-only parser for the P06 unit suite. It reads the old script's embedded
 // JSON payload as inert data, NEVER executes the shell, and pins fresh test output.
 // The independent P06 ladder still compares every payload vector and source digest.
sealed class ScriptFixtureSimulator(string fixturePath) : IIndependentRtlSimulator
{
    public Task<VerificationToolRun> RunAsync(VerificationMaterial material,
        string root, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string text = File.ReadAllText(fixturePath);
        if (text.Contains("exit 7", StringComparison.Ordinal))
            throw new VerificationRefusal("HWV0608", "Pinned tool exited 7: ééé");
        const string startTag = "CW_P06_PAYLOAD'\n";
        int from = text.IndexOf(startTag, StringComparison.Ordinal);
        if (from < 0)
            throw new VerificationRefusal("HWV0608", "Fixture-only output missing.");
        from += startTag.Length;
        int end = text.IndexOf("\nCW_P06_PAYLOAD", from, StringComparison.Ordinal);
        if (end < 0)
            throw new VerificationRefusal("HWV0608", "Fixture-only payload censored.");
        string payload = text[from..end] + "\n";
        string output = Path.Combine(root, "sim-output.json");
        if (File.Exists(output)) File.Delete(output); // fixture only; NOT native execution
        File.WriteAllText(output, payload, new UTF8Encoding(false));
        byte[] bytes = Encoding.UTF8.GetBytes(payload);
        VerificationToolPin pin = material.SimulatorTool!;
        return Task.FromResult(new VerificationToolRun(pin.Sha256, pin.Version,
            pin.ExactCommandLine, 0, bytes,
            ImmutableVerificationEvidence.Sha256(bytes),
            [new VerificationRtlFile("sim-output.json",
                ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(output)))]));
    }
}

sealed class FixedMaterialProvider(VerificationMaterial value) : IVerificationMaterialProvider
{
    public Task<VerificationMaterial?> CaptureAsync(HardwareBindingEntry b,
        HwValidatedDesign d,string root,CancellationToken ct) =>
        Task.FromResult<VerificationMaterial?>(value);
}
sealed class TestOracle : IGoldenHardwareOracle
{
    public Task<GoldenOutputVector> EvaluateAsync(HardwareBindingEntry binding,
        GoldenInputVector v,CancellationToken ct)
    {
        var lhs=Convert.ToUInt64(v.Inputs["lhs"][2..],16);
        var rhs=Convert.ToUInt64(v.Inputs["rhs"][2..],16);
        var low=unchecked((uint)lhs+(uint)rhs);
        var result=unchecked((ulong)(long)(int)low);
        return Task.FromResult(new GoldenOutputVector(new Dictionary<string,string>
        { ["result"]="0x"+result.ToString("x16") }));
    }
}
sealed class EmptySimulator : IIndependentRtlSimulator
{
    public Task<VerificationToolRun> RunAsync(VerificationMaterial material,
        string root,CancellationToken ct) =>
        Task.FromResult(new VerificationToolRun(material.SimulatorTool!.Sha256,
            material.SimulatorTool!.Version,material.SimulatorTool.ExactCommandLine,0,
            [],new string('a',64),[]));
}

sealed class MutatingSimulator(IIndependentRtlSimulator inner,string sourcePath)
    : IIndependentRtlSimulator
{
    public async Task<VerificationToolRun> RunAsync(VerificationMaterial material,
        string root,CancellationToken ct)
    {
        var result = await inner.RunAsync(material,root,ct);
        File.AppendAllText(sourcePath,"//malicious mutation during simulation");
        return result;
    }
}

sealed class ForgedProofTool(string bindingId, string hwirDigest,
    string rtlDigest, string targetDigest) : IIndependentVerificationTool
{
    public Task<VerificationToolRun> RunAsync(VerificationStage stage,
        VerificationMaterial material, string root,CancellationToken ct)
    {
        var pin = material.StageTools[stage];
        var file = "forged-proof-" + stage + ".log";
        var path = Path.Combine(root,file);
        File.WriteAllText(path,"This is NOT an independent formal proof.");
        var sha = ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(path));
        var artifactDigest = ImmutableVerificationEvidence.HashText(
            file + "\0" + sha + "\n");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Stage=stage,Verdict="proven",BindingId=bindingId,
            HwirDigest=hwirDigest,RtlDigest=rtlDigest,TargetDigest=targetDigest,
            Scope="all-outputs",Bound="exhaustive",
            ProofArtifactDigest=artifactDigest
        });
        return Task.FromResult(new VerificationToolRun(pin.Sha256,pin.Version,
            pin.ExactCommandLine,0,bytes,ImmutableVerificationEvidence.Sha256(bytes),
            [new VerificationRtlFile(file,sha)]));
    }
}
sealed class FixtureProofGate(bool valid) : IIndependentStageAttestationGate
{
    public Task<QualifiedStageAttestation?> VerifyAsync(VerificationStage stage,
        VerificationMaterial material,VerificationToolPin pin, VerificationToolRun run,
        string artifactDigest,CancellationToken ct)
    {
        var cert = new QualifiedStageAttestation(
            stage,"p06-fixture-attestation-only",
            ImmutableVerificationEvidence.HashText("fixture-cert"),
            pin.Sha256,run.OutputSha256,valid?artifactDigest:new string('f',64),
            ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(material.SourceFile)),
            ImmutableVerificationEvidence.HashText(File.ReadAllText(material.LockFile)),
            material.OracleSourceSha256,
            // These values are extracted from the actual injected fixture claim.
            JsonDocument.Parse(run.OutputPayload).RootElement.GetProperty("HwirDigest").GetString()!,
            JsonDocument.Parse(run.OutputPayload).RootElement.GetProperty("RtlDigest").GetString()!,
            JsonDocument.Parse(run.OutputPayload).RootElement.GetProperty("TargetDigest").GetString()!,
            "all-outputs","exhaustive");
        return Task.FromResult<QualifiedStageAttestation?>(cert);
    }
}
sealed class ForgedRetireComparator : IHardwareRetireTraceComparator
{
    public VerificationEvidence Compare(IReadOnlyList<RetireTraceEvent> golden,
        IReadOnlyList<RetireTraceEvent> rtl)
    {
        var forged = new VerificationEvidence("",VerificationStage.RetireTraceEquivalence,
            VerificationDisposition.Passed,"","","","",null,null,
            ImmutableVerificationEvidence.HashText("forged-retire"),null);
        return forged with { EvidenceId=ImmutableVerificationEvidence.ComputeId(forged) };
    }
}
sealed class ForgedCycleComparator : IHardwareCycleTraceComparator
{
    public VerificationEvidence Compare(IReadOnlyList<CycleTraceEvent> golden,
        IReadOnlyList<CycleTraceEvent> rtl)
    {
        var forged = new VerificationEvidence("",VerificationStage.CycleEquivalence,
            VerificationDisposition.Passed,"","","","",null,null,
            ImmutableVerificationEvidence.HashText("forged-cycle"),null);
        return forged with { EvidenceId=ImmutableVerificationEvidence.ComputeId(forged) };
    }
}

sealed class FixtureOracleGate(bool valid) : IIndependentOracleProvenanceGate
{
    public Task<QualifiedOracleAttestation?> VerifyAsync(IGoldenHardwareOracle oracle,
        VerificationMaterial material,HardwareBindingEntry binding,CancellationToken ct)
    {
        // Fixture gate only: exercising DI/binding contract, NOT external Golden proof.
        var certificate = new QualifiedOracleAttestation("p06-fixture-oracle-only",
            ImmutableVerificationEvidence.HashText("synthetic-oracle-certificate"),
            valid ? material.OracleSourceSha256 : new string('0',64),
            binding.BindingId, binding.Source.SourceDigest ?? "",
            binding.Source.SymbolDigest ?? "");
        return Task.FromResult<QualifiedOracleAttestation?>(certificate);
    }
}

sealed class InputReplaySimulator(string payload) : IIndependentRtlSimulator
{
    public Task<VerificationToolRun> RunAsync(VerificationMaterial material,
        string root,CancellationToken ct)
    {
        var pin = material.SimulatorTool!;
        var bytes = Encoding.UTF8.GetBytes(payload);
        // No newly generated output file: only the existing RTL input is claimed.
        return Task.FromResult(new VerificationToolRun(pin.Sha256,pin.Version,
            pin.ExactCommandLine,0,bytes,ImmutableVerificationEvidence.Sha256(bytes),
            material.RtlFiles));
    }
}

sealed class InputAliasSimulator(string payload) : IIndependentRtlSimulator
{
    public Task<VerificationToolRun> RunAsync(VerificationMaterial material,
        string root,CancellationToken ct)
    {
        var pin = material.SimulatorTool!;
        var source = material.RtlFiles[0];
        var alias = "copied-rtl-output.sv";
        File.Copy(Path.Combine(root,source.RelativePath),Path.Combine(root,alias),true);
        var bytes = Encoding.UTF8.GetBytes(payload);
        return Task.FromResult(new VerificationToolRun(pin.Sha256,pin.Version,
            pin.ExactCommandLine,0,bytes,ImmutableVerificationEvidence.Sha256(bytes),
            [new VerificationRtlFile(alias,source.Sha256)]));
    }
}
