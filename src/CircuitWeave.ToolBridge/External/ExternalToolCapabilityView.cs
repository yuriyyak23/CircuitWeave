using System.Collections.Immutable;

namespace CircuitWeave.ToolBridge.External;

/// <summary>
/// Read-only, non-authoritative projection of operator-approved pinned registrations.
/// The supplied registeredPins are a caller assertion, not introspection of the bridge:
/// IHardwareToolBridge does not expose registration state. A projection is NEVER
/// permission to invoke a tool or independent attestation that the bridge is configured.
/// Does not register executables, find tools on PATH, or launch anything.
/// </summary>
public sealed class ExternalToolCapabilityView : IExternalToolCapabilityView
{
    private readonly ImmutableArray<ExternalToolCapability> _projected;

    public ExternalToolCapabilityView(IHardwareToolBridge existingBridge,
        IEnumerable<PinnedTool> registeredPins, IEnumerable<ExternalToolProfile> profiles)
    {
        ArgumentNullException.ThrowIfNull(existingBridge);
        ArgumentNullException.ThrowIfNull(registeredPins);
        ArgumentNullException.ThrowIfNull(profiles);
        PinnedTool[] pins = registeredPins.Take(129).ToArray();
        ExternalToolProfile[] approved = profiles.Take(129).ToArray();
        if (pins.Length > 128 || approved.Length > 128 || approved.Any(p => p is null) ||
            pins.Any(p => p is null || !ExternalProfileRules.ValidId(p.Id)) ||
            pins.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != pins.Length ||
            approved.Select(p => p.Pin.Id).Distinct(StringComparer.Ordinal).Count() != approved.Length)
            throw new ExternalToolRefusal("CW-EXT01-PROFILE", "Ambiguous tool registration/projection.");
        foreach (ExternalToolProfile? profile in approved)
        {
            if (!pins.Any(pin => pin.Id == profile.Pin.Id &&
                pin.ExecutablePath == profile.Pin.ExecutablePath &&
                string.Equals(pin.Sha256, profile.Pin.Sha256, StringComparison.OrdinalIgnoreCase)))
                throw new ExternalToolRefusal("CW-EXT01-PIN", "Profile does not match explicit ToolBridge pin.");
        }

        _projected = [.. approved.SelectMany(p => p.Capabilities).OrderBy(
            c => c.ProviderId, StringComparer.Ordinal).ThenBy(
            c => c.CapabilityId, StringComparer.Ordinal)];
        if (_projected.Select(c => (c.ProviderId, c.CapabilityId)).Distinct().Count() != _projected.Length)
            throw new ExternalToolRefusal("CW-EXT01-PROFILE", "Duplicate projected capability.");
    }

    public IReadOnlyList<ExternalToolCapability> DescribeCapabilities() => _projected;
}
