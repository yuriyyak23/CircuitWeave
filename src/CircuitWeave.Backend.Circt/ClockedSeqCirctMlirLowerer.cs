using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CircuitWeave.Backend;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Backend.Circt;

/// <summary>Candidate MLIR for a single directly driven synchronous register.</summary>
internal sealed class ClockedSeqCirctMlirLowerer : IHardwareMlirLowerer
{
    public HardwareMlirModule LowerToMlir(HwValidatedDesign candidate, HardwareBackendOptions options,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        static CirctScalarCandidateException Refusal(string reason) => new("HWC0710", reason);
        if (options.BackendId != "circt-cli" || candidate.Design.Modules.Count != 1)
            throw Refusal("Expected one clocked module and explicit circt-cli backend.");
        HwModule original = candidate.Design.Modules.Single();
        if (original.Ports.Count != 5 || original.Nodes.Count != 2 || original.Instances.Count != 0)
            throw Refusal("Expected one direct register with clock, reset, enable, data and output.");
        var serializer = new CanonicalHwirSerializer();
        byte[] bytes = serializer.Serialize(candidate);
        HwValidationResult check = new FailClosedHardwareIrValidator().Validate(serializer.Deserialize(bytes), cancellationToken);
        if (!check.Accepted || check.Validated is null || check.Validated.CanonicalDigest != candidate.CanonicalDigest)
            throw Refusal("Invalid or changed HWIR identity.");
        HwModule module = check.Validated.Design.Modules.Single();
        var register = module.Nodes.OfType<HwRegisterNode>().SingleOrDefault();
        var drive = module.Nodes.OfType<HwOutputDriveNode>().SingleOrDefault();
        if (register is null || drive is null || drive.Value != register.Id ||
            register.Reset is not { Kind: HwResetKind.Synchronous, Polarity: HwResetPolarity.ActiveHigh } reset ||
            register.Enable is null || register.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold ||
            register.InitialValue is not null || register.Type.Width is < 1 or > 64 || register.Type.FourState ||
            module.ClockDomains is not { Count: 1 } domains || domains[0].Edge != HwClockEdge.Rising)
            throw Refusal("Unsupported register, reset or clock policy.");
        HwPortContract? Port(string name) => module.Ports.SingleOrDefault(p => p.Name == name);
        var clock = Port(register.Clock);
        var resetPort = Port(reset.Signal);
        var enable = Port(register.Enable);
        var data = Port(register.NextValue);
        var output = Port(drive.OutputPort);
        static bool BitInput(HwPortContract? p, HwSignalKind kind) =>
            p is { Direction: HwPortDirection.Input, Type.Width: 1, Type.FourState: false } && p.Kind == kind;
        if (!BitInput(clock, HwSignalKind.Clock) || !BitInput(resetPort, HwSignalKind.Reset) ||
            !BitInput(enable, HwSignalKind.Data) || data is not { Direction: HwPortDirection.Input, Kind: HwSignalKind.Data } ||
            output is not { Direction: HwPortDirection.Output, Kind: HwSignalKind.Data } ||
            data.Type != register.Type || output.Type != register.Type ||
            new[] { register.Clock, reset.Signal, register.Enable, register.NextValue, drive.OutputPort }.Distinct().Count() != 5 ||
            !module.Ports.Select(p => p.Name).Append(module.Name).All(n => Regex.IsMatch(n, "^[a-zA-Z_][a-zA-Z0-9_]*$")))
            throw Refusal("Unsupported direct register interface.");
        int width = register.Type.Width;
        if (reset.Value.Length != width || reset.Value.Any(c => c is not ('0' or '1')))
            throw Refusal("Invalid reset word.");
        BigInteger resetValue = BigInteger.Zero;
        foreach (char bit in reset.Value)
            resetValue = (resetValue << 1) + (bit == '1' ? 1 : 0);
        // Use the original names as SSA identifiers, and choose a disjoint internal prefix.
        string prefix = "cw_seq_";
        while (module.Ports.Any(p => p.Name.StartsWith(prefix, StringComparison.Ordinal))) prefix += "_";
        string ports = string.Join(", ", module.Ports.Select(p => p.Direction == HwPortDirection.Input
            ? $"in %{p.Name} : i{p.Type.Width}" : $"out {p.Name} : i{p.Type.Width}"));
        string text = FormattableString.Invariant($"module {{\n  hw.module @{module.Name}({ports}) {{\n    %{prefix}clock = seq.to_clock %{register.Clock}\n    %{prefix}reset = hw.constant {resetValue} : i{width}\n    %{prefix}q = seq.compreg.ce %{register.NextValue}, %{prefix}clock, %{register.Enable} reset %{reset.Signal}, %{prefix}reset : i{width}\n    hw.output %{prefix}q : i{width}\n  }}\n}}\n");
        return new(text, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))));
    }
}
