using System.Text;
using System.Text.Json;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>
/// Runs each stage exactly once, independently of caller-supplied binding status.
/// Never grants verified binding or accepted RTL; P02 owns that authority.
/// </summary>
public sealed class IndependentVerificationRunner(
    IVerificationMaterialProvider? provider, IGoldenHardwareOracle? oracle,
    IIndependentRtlSimulator? simulator, IIndependentVerificationTool? tools,
    IHardwareRetireTraceComparator retire, IHardwareCycleTraceComparator cycles,
    IIndependentStageAttestationGate? attestationGate,
    IIndependentOracleProvenanceGate? oracleProvenanceGate)
{
    private static readonly VerificationStage[] All = Enum.GetValues<VerificationStage>();
    private static readonly HashSet<VerificationStage> AlwaysRequired =
    [
        VerificationStage.SourceIdentity, VerificationStage.HardwareAdmission,
        VerificationStage.CanonicalHwir, VerificationStage.GoldenVectors,
        VerificationStage.RtlSimulation, VerificationStage.BoundedFormal,
        VerificationStage.RtlEquivalence
    ];

    public async Task<VerificationLadderResult> RunAsync(HardwareBindingEntry binding,
        HwValidatedDesign design, string rtlDirectory, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(design);
        ct.ThrowIfCancellationRequested();
        Dictionary<VerificationStage, VerificationEvidence> outcomes = new Dictionary<VerificationStage, VerificationEvidence>();
        // Exact output artifact paths from already qualified tool runs. The
        // initial digest is insufficient if later stages overwrite these files.
        Dictionary<VerificationStage, IReadOnlyList<VerificationRtlFile>> completedOutputs = new();
        List<HwDiagnostic> diagnostics = new List<HwDiagnostic>();
        VerificationMaterial? material = null;
        string rtlRoot = rtlDirectory;
        string source = ""; string hwir = ""; string rtl = "";
        string lockDigest = ""; string toolchain = ""; string target = ""; string oracleDigest = "";
        string inputDigest = "";

        void Put(VerificationStage stage, VerificationDisposition status, string? code = null,
            string? reason = null, string? artifact = null, string? command = null,
            int? exit = null, string? output = null, string? version = null, string? toolBinary = null,
            string? authority = null, string? authorityEvidence = null,
            string? oracleAuthority = null, string? oracleAuthorityEvidence = null,
            byte[]? rawOutputPayload = null)
        {
            VerificationEvidence entry = new VerificationEvidence("", stage, status, source, hwir, rtl, toolchain,
                command, exit, artifact, reason)
            {
                LockDigest = lockDigest, TargetDigest = target, OracleSourceDigest = oracleDigest,
                InputSha256 = inputDigest, OutputSha256 = output ?? "",
                ToolVersion = version, ToolBinarySha256 = toolBinary ?? "",
                AuthorityId = authority, AuthorityEvidenceSha256 = authorityEvidence,
                OracleAuthorityId = oracleAuthority,
                OracleAuthorityEvidenceSha256 = oracleAuthorityEvidence,
                RawOutputPayload = rawOutputPayload?.ToArray() ?? [],
                DiagnosticCode = code
            };
            entry = entry with { EvidenceId = ImmutableVerificationEvidence.ComputeId(entry) };
            outcomes[stage] = entry;
            if (code is not null)
                diagnostics.Add(new HwDiagnostic(code,
                    status is VerificationDisposition.Failed or VerificationDisposition.Blocked
                        ? HwDiagnosticSeverity.Error : HwDiagnosticSeverity.Warning,
                    reason ?? status.ToString()));
        }

        HashSet<VerificationStage> required = new(AlwaysRequired);
        try
        {
            if (binding.Policy?.RequiredLadder is null)
                throw new VerificationRefusal("HWV0600", "Missing required-ladder policy.");
            foreach (string label in binding.Policy.RequiredLadder)
                required.Add(ParseStage(label));
            if (provider is null)
                throw new VerificationRefusal("HWV0600", "No independent material provider configured.");
            material = await provider.CaptureAsync(binding, design, rtlDirectory, ct)
                .ConfigureAwait(false);
            if (material is null)
                throw new VerificationRefusal("HWV0600", "No verification material supplied.");
            // A frozen Core session is not caller-defined test data. Replay its pins
            // before ANY Golden callback or ToolBridge action, not only at the end.
            RequireFrozenIntegrity(material, binding, ct);
            rtlRoot = material.FrozenRtlDirectory ?? rtlDirectory;
            foreach (VerificationRequirement requirement in material.Requirements)
            {
                if (!Enum.IsDefined(requirement.Stage))
                    throw new VerificationRefusal("HWV0600", "Unknown verification stage requirement.");
                if (requirement.Mandatory) required.Add(requirement.Stage);
            }
            if (material.Requirements.GroupBy(x => x.Stage).Any(g => g.Count() > 1))
                throw new VerificationRefusal("HWV0600", "Duplicate stage requirement.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            VerificationRefusal? refusal = ex as VerificationRefusal;
            string code = refusal?.Code ?? "HWV0600";
            foreach (VerificationStage stage in All)
                Put(stage, required.Contains(stage) ? VerificationDisposition.Blocked :
                    VerificationDisposition.NotRun, required.Contains(stage) ? code : null,
                    required.Contains(stage) ? ex.Message : "Optional stage not configured.");
            return Finish();
        }

        VerificationLadderResult Finish()
        {
            ct.ThrowIfCancellationRequested();
            foreach (VerificationStage stage in All)
                if (!outcomes.ContainsKey(stage))
                    Put(stage, required.Contains(stage) ? VerificationDisposition.Blocked :
                        VerificationDisposition.NotRun, required.Contains(stage) ? "HWV0616" : null,
                        required.Contains(stage) ? "Mandatory independent stage absent." :
                            "Optional stage not performed.");
            // Seal every record against the *same* final provenance chain. Early
            // stages never retain a partial chain after subsequent checks complete.
            IReadOnlyList<VerificationEvidence> sorted = ImmutableVerificationEvidence.Freeze(All.Select(stage =>
            {
                VerificationEvidence complete = outcomes[stage] with
                {
                    SourceDigest = source, HwirDigest = hwir, RtlDigest = rtl,
                    ToolchainDigest = toolchain, LockDigest = lockDigest,
                    TargetDigest = target, OracleSourceDigest = oracleDigest,
                    InputSha256 = inputDigest
                };
                return complete with
                {
                    EvidenceId = ImmutableVerificationEvidence.ComputeId(complete)
                };
            }));
            VerificationEvidence[] mandatory = sorted.Where(e => required.Contains(e.Stage)).ToArray();
            VerificationDisposition status = sorted.Any(e => e.Disposition == VerificationDisposition.Failed)
                ? VerificationDisposition.Failed
                : mandatory.Any(e => e.Disposition != VerificationDisposition.Passed)
                    ? VerificationDisposition.Blocked : VerificationDisposition.Passed;
            ct.ThrowIfCancellationRequested();
            return new VerificationLadderResult(binding.BindingId, status, sorted,
                ImmutableVerificationEvidence.Freeze(diagnostics))
            {
                RequiredStages = ImmutableVerificationEvidence.Freeze(
                    All.Where(stage => required.Contains(stage)))
            };
        }

        // A preexisting binding status is intentionally NOT used as proof.
        bool provenanceOk = false;
        try
        {
            if (design.Design.Toolchain.HardwareLanguageProfile != binding.Policy.LanguageProfile)
                throw new VerificationRefusal("HWV0603",
                    "HWIR hardware-language profile differs from the exact binding policy.");
            if (material.Manifest is null || material.Target is null ||
                material.Resolutions is null || string.IsNullOrWhiteSpace(binding.BindingId) ||
                material.Manifest.Bindings.Count == 0 ||
                material.Manifest.Bindings.Count(x => x.BindingId == binding.BindingId) != 1 ||
                JsonSerializer.Serialize(material.Manifest.Bindings.Single(x =>
                    x.BindingId == binding.BindingId)) != JsonSerializer.Serialize(binding))
                throw new VerificationRefusal("HWV0603",
                    "Manifest must contain the exact binding and independent resolution.");
            string sourceActual = ImmutableVerificationEvidence.ReadPinnedFile(material.SourceFile, cancellationToken: ct);
            if (sourceActual != binding.Source.SourceDigest ||
                !ImmutableVerificationEvidence.IsSha256(binding.Source.SymbolDigest))
                throw new VerificationRefusal("HWV0603", "Source body or symbol SHA-256 stale.");
            source = sourceActual;
            string rawLock = ImmutableVerificationEvidence.ReadBoundedUtf8Text(material.LockFile, cancellationToken: ct);
            HardwareBindingsLock parsedLock = HardwareBindingLockCodec.Parse(rawLock);
            if (rawLock != HardwareBindingLockCodec.CanonicalJson(parsedLock))
                throw new VerificationRefusal("HWV0603", "Lock JSON is not canonical.");
            HardwareBindingLockCodec.RequireCurrent(parsedLock, material.Manifest,
                material.Resolutions, material.Target);
            lockDigest = ImmutableVerificationEvidence.HashText(rawLock);
            target = parsedLock.TargetDigest;
            toolchain = parsedLock.ToolchainDigest;
            if (parsedLock.Bindings.SingleOrDefault(x => x.BindingId == binding.BindingId)
                is not { } locked || locked.SourceSymbolDigest != binding.Source.SymbolDigest ||
                binding.Policy.Target != material.Target.Name)
                throw new VerificationRefusal("HWV0603", "Lock/target/source linkage mismatch.");

            HwSourceOrigin? origin = design.Design.Modules.SingleOrDefault(x => x.Id == design.Design.TopModule)?.Origin;
            if (origin is null || origin.Repository != binding.Source.Repository ||
                origin.Commit != binding.Source.Commit || origin.Path != binding.Source.Path ||
                origin.Assembly != binding.Source.Assembly || origin.Type != binding.Source.Type ||
                origin.Member != binding.Source.Member ||
                origin.IdentityDigest != binding.Source.SymbolDigest)
                throw new VerificationRefusal("HWV0603", "HWIR primary source origin mismatch.");
            provenanceOk = true;
            Put(VerificationStage.SourceIdentity, VerificationDisposition.Passed,
                artifact: lockDigest);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Put(VerificationStage.SourceIdentity, VerificationDisposition.Blocked,
                "HWV0603", ex.Message);
        }

        bool admissionOk = false;
        if (provenanceOk)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                HwValidationResult validation = new ScalarCombinationalHardwareIrValidator()
                    .Validate(design.Design, ct);
                if (!validation.Accepted || validation.Validated is null ||
                    design.Diagnostics is null ||
                    design.Diagnostics.Any(d => d.Severity == HwDiagnosticSeverity.Error) ||
                    validation.Validated.CanonicalDigest != design.CanonicalDigest)
                    throw new VerificationRefusal("HWV0604",
                        "HWIR semantic admission or validated digest mismatch.");
                admissionOk = true;
                Put(VerificationStage.HardwareAdmission, VerificationDisposition.Passed,
                    artifact: design.CanonicalDigest);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                Put(VerificationStage.HardwareAdmission, VerificationDisposition.Blocked,
                    "HWV0604", ex.Message);
            }
        }

        bool hwirOk = false;
        if (admissionOk)
        {
            try
            {
                hwir = ImmutableVerificationEvidence.ReadPinnedFile(material.HwirFile, cancellationToken: ct);
                if (!ImmutableVerificationEvidence.IsSha256(design.CanonicalDigest) ||
                    hwir != design.CanonicalDigest)
                    throw new VerificationRefusal("HWV0605",
                        "Immutable canonical HWIR bytes are absent or stale; P03 serialization required.");
                hwirOk = true;
                Put(VerificationStage.CanonicalHwir, VerificationDisposition.Passed,
                    artifact: hwir);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                Put(VerificationStage.CanonicalHwir, VerificationDisposition.Blocked,
                    "HWV0605", ex.Message);
            }
        }

        bool rtlOk = false;
        if (hwirOk)
        {
            try
            {
                rtl = ImmutableVerificationEvidence.HashFiles(rtlRoot, material.RtlFiles, cancellationToken: ct);
                rtlOk = true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                Put(VerificationStage.RtlSimulation, VerificationDisposition.Blocked,
                    "HWV0606", ex.Message);
            }
        }

        List<GoldenOutputVector>? expected = null;
        if (hwirOk && rtlOk)
        {
            try
            {
                oracleDigest = ImmutableVerificationEvidence.ReadPinnedFile(material.OracleSourceFile, cancellationToken: ct);
                if (oracleDigest != material.OracleSourceSha256 || oracle is null ||
                    material.Vectors.Count is 0 or > 4096)
                    throw new VerificationRefusal("HWV0607", "Pinned independent Golden oracle/vectors unavailable.");
                if (oracleProvenanceGate is null)
                    throw new VerificationRefusal("HWV0620",
                        "No independent authority tying the injected oracle to Golden source.");
                QualifiedOracleAttestation? oracleAttestation = await oracleProvenanceGate.VerifyAsync(
                    oracle, material, binding, ct).ConfigureAwait(false);
                if (oracleAttestation is null ||
                    string.IsNullOrWhiteSpace(oracleAttestation.AuthorityId) ||
                    !ImmutableVerificationEvidence.IsSha256(
                        oracleAttestation.AuthorityEvidenceSha256) ||
                    oracleAttestation.OracleSourceDigest != oracleDigest ||
                    oracleAttestation.SourceDigest != source ||
                    oracleAttestation.SymbolDigest != binding.Source.SymbolDigest ||
                    oracleAttestation.BindingId != binding.BindingId)
                    throw new VerificationRefusal("HWV0620",
                        "Golden oracle qualification does not bind the source and symbol.");
                HwModule module = design.Design.Modules.Single(m => m.Id == design.Design.TopModule);
                Dictionary<string, HwBitVectorType> inputPorts = module.Ports.Where(x => x.Direction == HwPortDirection.Input)
                    .ToDictionary(x => x.Name, x => x.Type, StringComparer.Ordinal);
                Dictionary<string, HwBitVectorType> outputPorts = module.Ports.Where(x => x.Direction == HwPortDirection.Output)
                    .ToDictionary(x => x.Name, x => x.Type, StringComparer.Ordinal);
                HashSet<string> inputs = inputPorts.Keys.ToHashSet(StringComparer.Ordinal);
                HashSet<string> outputs = outputPorts.Keys.ToHashSet(StringComparer.Ordinal);
                int maxInputNameLength = inputs.Count == 0 ? 0 : inputs.Max(name => name.Length);
                int maxOutputNameLength = outputs.Count == 0 ? 0 : outputs.Max(name => name.Length);
                if (inputs.Count == 0 || outputs.Count == 0 ||
                    material.Vectors.Any(v => v is null || v.Inputs is null || v.Inputs.Count != inputs.Count ||
                        v.Inputs.Keys.Any(key => key is null || key.Length > maxInputNameLength) ||
                        !v.Inputs.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(inputs) ||
                        v.Inputs.Any(item => !CanonicalHex(item.Value, inputPorts[item.Key]))))
                    throw new VerificationRefusal("HWV0607", "Golden vector input ports/values invalid.");
                // Preserve vector order and exact encoding (including signedness).
                string vectorJson = JsonSerializer.Serialize(material.Vectors);
                inputDigest = ImmutableVerificationEvidence.HashText(vectorJson);
                if (material.ExpectedVectorPayloadSha256 is not null &&
                    inputDigest != material.ExpectedVectorPayloadSha256)
                    throw new VerificationRefusal("HWV1012",
                        "Frozen vector list was reordered, shortened or mutated.");
                expected = new List<GoldenOutputVector>(material.Vectors.Count);
                foreach (GoldenInputVector vector in material.Vectors)
                {
                    ct.ThrowIfCancellationRequested();
                    GoldenOutputVector? output = await oracle.EvaluateAsync(binding, vector, ct).ConfigureAwait(false);
                    if (output is null || output.Outputs is null || output.Outputs.Count != outputs.Count ||
                        output.Outputs.Keys.Any(key => key is null || key.Length > maxOutputNameLength) ||
                        !output.Outputs.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(outputs) ||
                        output.Outputs.Any(item => !CanonicalHex(item.Value,
                            outputPorts[item.Key])))
                        throw new VerificationRefusal("HWV0607", "Golden output missing exact port coverage.");
                    expected.Add(output);
                }
                Put(VerificationStage.GoldenVectors, VerificationDisposition.Passed,
                    artifact: ImmutableVerificationEvidence.HashText(JsonSerializer.Serialize(expected)),
                    oracleAuthority: oracleAttestation.AuthorityId,
                    oracleAuthorityEvidence: oracleAttestation.AuthorityEvidenceSha256);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                expected = null;
                string code = ex is VerificationRefusal refusal ? refusal.Code : "HWV0607";
                Put(VerificationStage.GoldenVectors, VerificationDisposition.Blocked,
                    code, ex.Message);
            }
        }

        if (expected is not null)
        {
            if (simulator is null || material.SimulatorTool is null)
                Put(VerificationStage.RtlSimulation, VerificationDisposition.Blocked,
                    "HWV0608", "No independent pinned RTL simulator configured.");
            else
            {
                try
                {
                    VerificationToolPin pin = material.SimulatorTool;
                    ValidateToolPin(pin, ct);
                    if (pin.Sha256 == oracleDigest)
                        throw new VerificationRefusal("HWV0608",
                            "Oracle and simulator must have distinct provenances.");
                    VerificationToolRun run = await simulator.RunAsync(material, rtlRoot, ct)
                        .ConfigureAwait(false);
                    string digest = CheckToolRun(run, pin, rtlRoot, material.RtlFiles, ct);
                    List<VerificationVectorPair>? pairs = JsonSerializer.Deserialize<List<VerificationVectorPair>>(run.OutputPayload);
                    if (pairs is null || pairs.Count != expected.Count)
                        throw new VerificationRefusal("HWV0610", "Simulation lacks complete paired vectors.");
                    for (int i = 0; i < pairs.Count; i++)
                    {
                        if (pairs[i] is null ||
                            !ImmutableVerificationEvidence.SameMap(pairs[i].Input.Inputs,
                                material.Vectors[i].Inputs) ||
                            !ImmutableVerificationEvidence.SameMap(pairs[i].Output.Outputs,
                                expected[i].Outputs))
                            throw new VerificationRefusal("HWV0611",
                                "RTL/Golden witness: " + JsonSerializer.Serialize(new
                                {
                                    index = i, input = material.Vectors[i],
                                    golden = expected[i], rtl = pairs[i].Output
                                }));
                    }
                    completedOutputs[VerificationStage.RtlSimulation] =
                        Array.AsReadOnly(run.OutputArtifacts.ToArray());
                    Put(VerificationStage.RtlSimulation, VerificationDisposition.Passed,
                        artifact: digest, command: run.ExactCommandLine,
                        exit: run.ExitCode, output: run.OutputSha256,
                        version: run.ToolVersion, toolBinary: run.ToolSha256,
                        rawOutputPayload: run.OutputPayload);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    VerificationRefusal? refusal = ex as VerificationRefusal;
                    Put(VerificationStage.RtlSimulation,
                        refusal?.Code == "HWV0611" ? VerificationDisposition.Failed :
                            VerificationDisposition.Blocked, refusal?.Code ?? "HWV0608", ex.Message);
                }
            }
        }

        foreach (VerificationStage stage in new[] {
            VerificationStage.BoundedFormal, VerificationStage.RtlEquivalence,
            VerificationStage.Synthesis, VerificationStage.TimingAndArea })
        {
            if (!hwirOk || !rtlOk || tools is null ||
                !material.StageTools.TryGetValue(stage, out VerificationToolPin? pin))
                continue;
            try
            {
                ValidateToolPin(pin, ct);
                VerificationToolRun run = await tools.RunAsync(stage, material, rtlRoot, ct)
                    .ConfigureAwait(false);
                string digest = CheckToolRun(run, pin, rtlRoot, material.RtlFiles, ct);
                VerificationToolClaim? proof = JsonSerializer.Deserialize<VerificationToolClaim>(run.OutputPayload);
                string requiredVerdict = stage is VerificationStage.BoundedFormal or
                    VerificationStage.RtlEquivalence ? "proven" : "completed";
                VerificationRequirement? requirement = material.Requirements.SingleOrDefault(x => x.Stage == stage);
                bool requiresProof = stage is VerificationStage.BoundedFormal or
                    VerificationStage.RtlEquivalence;
                if (proof is null || proof.Stage != stage ||
                    proof.Verdict != requiredVerdict ||
                    proof.BindingId != binding.BindingId ||
                    proof.HwirDigest != hwir || proof.RtlDigest != rtl ||
                    proof.TargetDigest != target || proof.ProofArtifactDigest != digest ||
                    string.IsNullOrWhiteSpace(proof.Scope) ||
                    (requiresProof && (requirement is null ||
                        string.IsNullOrWhiteSpace(requirement.Bound) ||
                        string.IsNullOrWhiteSpace(requirement.CoverageScope))) ||
                    (requirement is not null &&
                        (proof.Scope != requirement.CoverageScope ||
                         proof.Bound != requirement.Bound)))
                    throw new VerificationRefusal("HWV0609",
                        $"Unqualified {stage} outcome; tool output is not a scoped proof.");
                if (attestationGate is null)
                    throw new VerificationRefusal("HWV0619",
                        "No independent qualification gate for external tool claims.");
                QualifiedStageAttestation? certified = await attestationGate.VerifyAsync(stage, material,
                    pin, run, digest, ct).ConfigureAwait(false);
                if (certified is null || certified.Stage != stage ||
                    string.IsNullOrWhiteSpace(certified.AuthorityId) ||
                    !ImmutableVerificationEvidence.IsSha256(
                        certified.AuthorityEvidenceSha256) ||
                    certified.ToolSha256 != pin.Sha256 ||
                    certified.ToolOutputSha256 != run.OutputSha256 ||
                    certified.ArtifactDigest != digest ||
                    certified.SourceDigest != source ||
                    certified.LockDigest != lockDigest ||
                    certified.OracleSourceDigest != oracleDigest ||
                    certified.HwirDigest != hwir || certified.RtlDigest != rtl ||
                    certified.TargetDigest != target || certified.Scope != proof.Scope ||
                    certified.Bound != proof.Bound)
                    throw new VerificationRefusal("HWV0619",
                        "Independent authority attestation did not match tool output and scope.");
                completedOutputs[stage] = Array.AsReadOnly(run.OutputArtifacts.ToArray());
                Put(stage, VerificationDisposition.Passed,
                    artifact: digest, command: run.ExactCommandLine,
                    exit: run.ExitCode, output: run.OutputSha256,
                    version: run.ToolVersion, toolBinary: run.ToolSha256,
                    rawOutputPayload: run.OutputPayload,
                    authority: certified.AuthorityId,
                    authorityEvidence: certified.AuthorityEvidenceSha256);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                string code = ex is VerificationRefusal refusal ? refusal.Code : "HWV0609";
                Put(stage, VerificationDisposition.Blocked, code, ex.Message);
            }
        }

        if (hwirOk && rtlOk && material.GoldenRetire is not null &&
            material.RtlRetire is not null)
            Adopt(VerificationStage.RetireTraceEquivalence,
                retire.Compare(material.GoldenRetire, material.RtlRetire),
                new OrderedRetireTraceComparator().Compare(
                    material.GoldenRetire, material.RtlRetire));
        if (hwirOk && rtlOk && material.GoldenCycles is not null &&
            material.RtlCycles is not null)
            Adopt(VerificationStage.CycleEquivalence,
                cycles.Compare(material.GoldenCycles, material.RtlCycles),
                new ClockedCycleTraceComparator().Compare(
                    material.GoldenCycles, material.RtlCycles));

        // Replay the on-disk chain at completion. Every dependent stage receipt
        // is invalid if an input changes; blocking only SourceIdentity would leave
        // a misleading, seemingly usable Passed simulator/formal receipt.
        List<string> replayFailures = new();
        // Rehash the exact output manifest of every Passed simulator/formal/
        // equivalence/target tool after all other adapters have completed.
        foreach (KeyValuePair<VerificationStage, IReadOnlyList<VerificationRtlFile>> output
            in completedOutputs)
        {
            if (!outcomes.TryGetValue(output.Key, out VerificationEvidence? receipt) ||
                receipt.Disposition != VerificationDisposition.Passed) continue;
            try
            {
                string actual = ImmutableVerificationEvidence.HashFiles(rtlRoot, output.Value, cancellationToken: ct);
                if (actual != receipt.ArtifactDigest)
                {
                    replayFailures.Add("Tool output manifest changed: " + output.Key);
                    Put(output.Key, VerificationDisposition.Blocked, "HWV0618",
                        "Previously pinned tool output changed after its stage completed.");
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                replayFailures.Add("Tool output replay refused: " + output.Key +
                    ": " + ex.Message);
                Put(output.Key, VerificationDisposition.Blocked, "HWV0618",
                    "Previously pinned tool output could not be rehashed.");
            }
        }
        if (provenanceOk)
        {
            try
            {
                if (ImmutableVerificationEvidence.ReadPinnedFile(material.SourceFile, cancellationToken: ct) != source ||
                    ImmutableVerificationEvidence.ReadPinnedFile(material.LockFile, cancellationToken: ct) != lockDigest)
                {
                    replayFailures.Add("Source or canonical binding lock changed.");
                    Put(VerificationStage.SourceIdentity, VerificationDisposition.Blocked,
                        "HWV0618", "Source or canonical binding lock changed during verification.");
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                replayFailures.Add("Source/lock replay refused: " + ex.Message);
                Put(VerificationStage.SourceIdentity, VerificationDisposition.Blocked,
                    "HWV0618", ex.Message);
            }
        }
        if (hwirOk)
        {
            try
            {
                if (ImmutableVerificationEvidence.ReadPinnedFile(material.HwirFile, cancellationToken: ct) != hwir)
                {
                    replayFailures.Add("Canonical HWIR changed.");
                    Put(VerificationStage.CanonicalHwir, VerificationDisposition.Blocked,
                        "HWV0618", "Canonical HWIR changed during verification.");
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                replayFailures.Add("HWIR replay refused: " + ex.Message);
                Put(VerificationStage.CanonicalHwir, VerificationDisposition.Blocked,
                    "HWV0618", ex.Message);
            }
        }
        if (rtlOk)
        {
            try
            {
                if (ImmutableVerificationEvidence.HashFiles(rtlRoot, material.RtlFiles, cancellationToken: ct) != rtl)
                {
                    replayFailures.Add("Pinned RTL changed.");
                    Put(VerificationStage.RtlSimulation, VerificationDisposition.Blocked,
                        "HWV0618", "RTL input changed during tool execution.");
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                replayFailures.Add("RTL replay refused: " + ex.Message);
                Put(VerificationStage.RtlSimulation, VerificationDisposition.Blocked,
                    "HWV0618", ex.Message);
            }
        }
        if (oracleDigest.Length != 0)
        {
            try
            {
                if (ImmutableVerificationEvidence.ReadPinnedFile(material.OracleSourceFile, cancellationToken: ct) != oracleDigest)
                {
                    replayFailures.Add("Oracle source changed.");
                    Put(VerificationStage.GoldenVectors, VerificationDisposition.Blocked,
                        "HWV0618", "Golden oracle source changed during run.");
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                replayFailures.Add("Oracle source replay refused: " + ex.Message);
                Put(VerificationStage.GoldenVectors, VerificationDisposition.Blocked,
                    "HWV0618", ex.Message);
            }
        }

        // Recheck both the captured artifacts and their still-live producer inputs.
        // A tool that rewrites original files after snapshotting cannot preserve PASS.
        if (material.OriginalInputPins.Count != 0 || material.FrozenInputPins.Count != 0)
        {
            try
            {
                foreach (VerificationFilePin pin in material.OriginalInputPins
                    .Concat(material.FrozenInputPins))
                {
                    ct.ThrowIfCancellationRequested();
                    if (!ImmutableVerificationEvidence.IsSha256(pin.Sha256) ||
                        ImmutableVerificationEvidence.ReadPinnedFile(
                            pin.AbsolutePath, 32 * 1024 * 1024, ct) != pin.Sha256)
                        throw new VerificationRefusal("HWV1012",
                            "Original or frozen material mutated: " + pin.AbsolutePath);
                }
                if (inputDigest.Length != 0 && inputDigest !=
                    ImmutableVerificationEvidence.HashText(JsonSerializer.Serialize(material.Vectors)))
                    throw new VerificationRefusal("HWV1012", "Frozen vector order or content changed.");
                if ((material.ManifestSnapshotSha256 is not null &&
                    ImmutableVerificationEvidence.HashText(JsonSerializer.Serialize(material.Manifest)) !=
                        material.ManifestSnapshotSha256) ||
                    (material.ResolutionSnapshotSha256 is not null &&
                    ImmutableVerificationEvidence.HashText(JsonSerializer.Serialize(material.Resolutions)) !=
                        material.ResolutionSnapshotSha256) ||
                    (material.TargetSnapshotSha256 is not null &&
                    ImmutableVerificationEvidence.HashText(JsonSerializer.Serialize(material.Target)) !=
                        material.TargetSnapshotSha256))
                    throw new VerificationRefusal("HWV1012",
                        "Mutable session manifest, resolution or target changed.");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                replayFailures.Add("Frozen producer/snapshot replay refused: " + ex.Message);
                Put(VerificationStage.SourceIdentity, VerificationDisposition.Blocked,
                    "HWV1012", ex.Message);
                Put(VerificationStage.GoldenVectors, VerificationDisposition.Blocked,
                    "HWV1012", "Frozen verification inputs no longer match captured bytes.");
            }
        }

        if (replayFailures.Count != 0)
        {
            string reason = string.Join(" | ", replayFailures);
            foreach (VerificationStage stage in All)
            {
                if (outcomes.TryGetValue(stage, out VerificationEvidence? prior) &&
                    prior.Disposition is VerificationDisposition.Passed or VerificationDisposition.Failed)
                {
                    // Preserve native command and hashes only in immutable external
                    // audit logs; the stage result itself must no longer claim proof.
                    Put(stage, VerificationDisposition.Blocked, "HWV1014",
                        "Dependent evidence invalidated by changed inputs: " + reason);
                }
            }
        }

        return Finish();

        void Adopt(VerificationStage stage, VerificationEvidence? compared,
            VerificationEvidence baseline)
        {
            // A DI-supplied comparer is not itself an architectural authority.
            // Re-evaluate its entire outcome with the trusted bounded comparator.
            // Hashing a dishonest PASS cannot turn it into an independent trace check.
            if (compared is null || compared.Stage != stage ||
                !ImmutableVerificationEvidence.IsAuthenticId(compared) ||
                compared.Disposition != baseline.Disposition ||
                compared.ArtifactDigest != baseline.ArtifactDigest ||
                compared.DiagnosticCode != baseline.DiagnosticCode ||
                compared.FailureReason != baseline.FailureReason)
            {
                Put(stage, VerificationDisposition.Blocked, "HWV0617",
                    "Injected comparator result disagrees with independently recomputed trace.");
                return;
            }
            Put(stage, baseline.Disposition, baseline.DiagnosticCode,
                baseline.FailureReason, baseline.ArtifactDigest);
        }
    }

    /// <summary>
    /// A v1 frozen capture has one fixed, externally pinned AddWord vector catalogue.
    /// Comparing a mutable array to its mutable self-reported digest is insufficient:
    /// regenerate the exact canonical 22 vectors from the allowlisted source selector.
    /// Existing non-frozen P06 adapters retain their earlier contract.
    /// </summary>
    private static void RequireFrozenIntegrity(VerificationMaterial material,
        HardwareBindingEntry binding, CancellationToken ct)
    {
        if (material.FrozenRtlDirectory is null) return;
        if (!PinnedAddWordOracle.IsSelectedBinding(binding) ||
            material.OriginalInputPins is not { Count: > 0 } ||
            material.FrozenInputPins is not { Count: > 0 } ||
            material.Manifest is null || material.Resolutions is null ||
            material.Target is null || material.Vectors is null ||
            !Path.IsPathFullyQualified(material.FrozenRtlDirectory))
            throw new VerificationRefusal("HWV1013",
                "Frozen v1 session requires complete owned AddWord material and file pins.");

        // A caller cannot relabel an arbitrary directory and a one-item pin list
        // as a complete captured session. Require the exact v1 on-disk inventory.
        string rtlDirectory = Path.GetFullPath(material.FrozenRtlDirectory);
        string captureRoot = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(
            rtlDirectory)) ?? "";
        string capturedPrefix = Path.TrimEndingDirectorySeparator(captureRoot) +
            Path.DirectorySeparatorChar;
        if (Path.GetFileName(captureRoot) != "cw-int10-frozen" ||
            Path.GetFileName(rtlDirectory) != "rtl" ||
            !Directory.Exists(rtlDirectory) ||
            !ImmutableVerificationEvidence.IsSha256(material.VectorSetSha256))
            throw new VerificationRefusal("HWV1013",
                "Frozen v1 session layout/manifest digest invalid.");

        bool IsFrozenPinned(string file) =>
            material.FrozenInputPins.Any(pin => pin is not null &&
                string.Equals(Path.GetFullPath(pin.AbsolutePath),
                    Path.GetFullPath(file), StringComparison.Ordinal));
        string[] mandatoryFiles =
        [
            material.SourceFile, material.OracleSourceFile, material.LockFile,
            material.HwirFile, material.OracleAssemblyFile ?? "",
            material.OraclePdbFile ?? "",
            Path.Combine(captureRoot, "vectors.v1.json"),
            Path.Combine(captureRoot, "manifest.json"),
            Path.Combine(captureRoot, "resolution.json"),
            Path.Combine(captureRoot, "target.json"),
            Path.Combine(captureRoot, "rtl-output-manifest.json")
        ];
        if (material.RtlFiles is null || material.RtlFiles.Count is < 1 or > 128 ||
            mandatoryFiles.Any(file => string.IsNullOrWhiteSpace(file) ||
                !IsFrozenPinned(file)) ||
            material.RtlFiles.Any(file => file is null ||
                !IsFrozenPinned(ImmutableVerificationEvidence.ResolveConfined(
                    rtlDirectory, file.RelativePath))) ||
            material.FrozenInputPins.Any(pin => pin is null ||
                !Path.GetFullPath(pin.AbsolutePath).StartsWith(
                    capturedPrefix, StringComparison.Ordinal)) ||
            material.OriginalInputPins.Any(pin => pin is null ||
                Path.GetFullPath(pin.AbsolutePath).StartsWith(
                    capturedPrefix, StringComparison.Ordinal)) ||
            material.FrozenInputPins.Select(pin => Path.GetFullPath(pin.AbsolutePath))
                .Distinct(StringComparer.Ordinal).Count() != material.FrozenInputPins.Count ||
            material.FrozenInputPins.SingleOrDefault(pin =>
                string.Equals(Path.GetFullPath(pin.AbsolutePath),
                    Path.Combine(captureRoot, "vectors.v1.json"),
                    StringComparison.Ordinal))?.Sha256 != material.VectorSetSha256)
            throw new VerificationRefusal("HWV1013",
                "Incomplete or aliased frozen source, closure, vector or RTL inventory.");

        var canonicalVectors = PinnedAddWordOracle.CreateVectors(binding);
        if (material.Vectors is null || material.Vectors.Count != canonicalVectors.Count)
            throw new VerificationRefusal("HWV1012",
                "Frozen AddWord vector count, order or values differ from canonical catalogue.");
        foreach (GoldenInputVector vector in material.Vectors)
        {
            ct.ThrowIfCancellationRequested();
            if (vector?.Inputs is null || vector.Inputs.Count != 2 ||
                vector.Inputs.Any(pair => pair.Key is null || pair.Key.Length != 3 ||
                    pair.Value is null || pair.Value.Length != 18))
                throw new VerificationRefusal("HWV1012",
                    "Frozen AddWord vector count, order or values differ from canonical catalogue.");
        }
        ct.ThrowIfCancellationRequested();
        string expected = JsonSerializer.Serialize(canonicalVectors);
        string received = JsonSerializer.Serialize(material.Vectors);
        ct.ThrowIfCancellationRequested();
        string expectedDigest = ImmutableVerificationEvidence.HashText(expected);
        if (!string.Equals(expected, received, StringComparison.Ordinal) ||
            material.ExpectedVectorPayloadSha256 != expectedDigest)
            throw new VerificationRefusal("HWV1012",
                "Frozen AddWord vector count, order or values differ from canonical catalogue.");

        if (material.ManifestSnapshotSha256 is null ||
            material.ResolutionSnapshotSha256 is null ||
            material.TargetSnapshotSha256 is null ||
            ImmutableVerificationEvidence.HashText(JsonSerializer.Serialize(material.Manifest)) !=
                material.ManifestSnapshotSha256 ||
            ImmutableVerificationEvidence.HashText(JsonSerializer.Serialize(material.Resolutions)) !=
                material.ResolutionSnapshotSha256 ||
            ImmutableVerificationEvidence.HashText(JsonSerializer.Serialize(material.Target)) !=
                material.TargetSnapshotSha256)
            throw new VerificationRefusal("HWV1012",
                "Frozen authoring manifest, resolution or target digest missing/stale.");

        foreach (VerificationFilePin pin in material.OriginalInputPins
            .Concat(material.FrozenInputPins))
        {
            ct.ThrowIfCancellationRequested();
            if (pin is null || !ImmutableVerificationEvidence.IsSha256(pin.Sha256) ||
                !Path.IsPathFullyQualified(pin.AbsolutePath) ||
                ImmutableVerificationEvidence.ReadPinnedFile(pin.AbsolutePath,
                    32 * 1024 * 1024, ct) != pin.Sha256)
                throw new VerificationRefusal("HWV1012",
                    "Producer/frozen input changed before verification.");
        }
    }

    private sealed record VerificationToolClaim(VerificationStage Stage, string Verdict,
        string BindingId, string HwirDigest, string RtlDigest, string TargetDigest,
        string Scope, string? Bound, string ProofArtifactDigest);

    private static bool CanonicalHex(string? text, HwBitVectorType type)
    {
        if (type is null || type.FourState || type.Width is < 1 or > 65536 ||
            text is null || !text.StartsWith("0x", StringComparison.Ordinal))
            return false;
        int digits = (type.Width + 3) / 4;
        if (text.Length != digits + 2)
            return false;
        foreach (char ch in text.AsSpan(2))
            if (ch is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
                return false;
        int remainder = type.Width % 4;
        if (remainder is 0) return true;
        int first = text[2] is >= '0' and <= '9' ? text[2] - '0' :
            text[2] - 'a' + 10;
        return first < (1 << remainder);
    }

    private static VerificationStage ParseStage(string label)
    {
        if (string.IsNullOrWhiteSpace(label))
            throw new VerificationRefusal("HWV0600", "Empty required stage.");
        string normalized = new string(label.Where(char.IsLetterOrDigit).ToArray());
        foreach (VerificationStage value in All)
            if (string.Equals(value.ToString(), normalized, StringComparison.OrdinalIgnoreCase))
                return value;
        throw new VerificationRefusal("HWV0600", $"Unknown mandatory stage '{label}'.");
    }

    private static void ValidateToolPin(VerificationToolPin pin, CancellationToken ct)
    {
        if (pin is null || !ImmutableVerificationEvidence.IsSha256(pin.Sha256) ||
            string.IsNullOrWhiteSpace(pin.Version) ||
            string.IsNullOrWhiteSpace(pin.ExactCommandLine) ||
            pin.Arguments is null || pin.Arguments.Count > 128 ||
            pin.Arguments.Any(a => a is null || a.Length > 8192) ||
            pin.ExactCommandLine != ImmutableVerificationEvidence.CanonicalCommand(pin) ||
            ImmutableVerificationEvidence.ReadPinnedFile(pin.ExecutablePath, cancellationToken: ct) != pin.Sha256)
            throw new VerificationRefusal("HWV0608", "Tool executable/command/version SHA pin invalid.");
    }

    private static string CheckToolRun(VerificationToolRun run, VerificationToolPin pin,
        string rtlDirectory, IReadOnlyList<VerificationRtlFile> inputRtl, CancellationToken ct)
    {
        if (run?.OutputArtifacts is null || inputRtl is null ||
            run.OutputArtifacts.Any(output => output is null ||
                inputRtl.Any(input => input.RelativePath == output.RelativePath ||
                    input.Sha256 == output.Sha256)))
            throw new VerificationRefusal("HWV0608",
                "Tool cannot return pinned RTL inputs as newly generated output artifacts.");
        if (run.ExitCode != 0 ||
            run.ToolSha256 != pin.Sha256 || run.ToolVersion != pin.Version ||
            run.ExactCommandLine != pin.ExactCommandLine ||
            run.OutputPayload is null || run.OutputPayload.Length is 0 or > 16_777_216 ||
            run.OutputSha256 != ImmutableVerificationEvidence.Sha256(run.OutputPayload) ||
            ImmutableVerificationEvidence.ReadPinnedFile(pin.ExecutablePath, cancellationToken: ct) != pin.Sha256)
            throw new VerificationRefusal("HWV0608", "Tool invocation/status/payload hash mismatch.");
        return ImmutableVerificationEvidence.HashFiles(rtlDirectory, run.OutputArtifacts, cancellationToken: ct);
    }
}
