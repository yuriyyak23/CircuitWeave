using CircuitWeave.ToolBridge;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>
/// Compatibility facade. CW-INT-11 removed its direct System.Diagnostics.Process
/// executor: ALL qualified execution is now delegated to IHardwareToolBridge.
/// The old constructor is retained for source compatibility but fails closed.
/// </summary>
public sealed class PinnedProcessVerificationAdapter :
    IIndependentRtlSimulator, IIndependentVerificationTool
{
    private readonly ToolBridgeVerificationAdapter? _approved;

    [Obsolete("Direct subprocess verification is disabled. Inject approved IHardwareToolBridge and explicit tool IDs.")]
    public PinnedProcessVerificationAdapter(
        IReadOnlyDictionary<VerificationStage, IReadOnlyList<string>> outputPaths,
        TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(outputPaths);
        _ = timeout;
        // Not a fixture shortcut; the absence of CW-INT-14 approved host is NotRun/Blocked.
    }

    public PinnedProcessVerificationAdapter(IHardwareToolBridge bridge,
        IReadOnlyDictionary<VerificationStage, string> toolIds,
        IReadOnlyDictionary<VerificationStage, IReadOnlyList<string>> outputPaths,
        TimeSpan? timeout = null)
    {
        _approved = new ToolBridgeVerificationAdapter(bridge, toolIds, outputPaths, timeout);
    }

    Task<VerificationToolRun> IIndependentRtlSimulator.RunAsync(
        VerificationMaterial material, string rtlDirectory, CancellationToken ct) =>
        _approved is null
            ? Task.FromException<VerificationToolRun>(new VerificationRefusal("HWV1100",
                "Direct-process adapter disabled: approved ToolBridge host required."))
            : ((IIndependentRtlSimulator)_approved).RunAsync(material, rtlDirectory, ct);

    Task<VerificationToolRun> IIndependentVerificationTool.RunAsync(
        VerificationStage stage, VerificationMaterial material,
        string rtlDirectory, CancellationToken ct) =>
        _approved is null
            ? Task.FromException<VerificationToolRun>(new VerificationRefusal("HWV1100",
                "Direct-process adapter disabled: approved ToolBridge host required."))
            : ((IIndependentVerificationTool)_approved).RunAsync(stage, material, rtlDirectory, ct);
}
