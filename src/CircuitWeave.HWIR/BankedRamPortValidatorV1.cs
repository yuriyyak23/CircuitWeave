using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

// Draft admission helper. It does not create an HwValidatedDesign.
internal static class BankedRamPortValidatorV1
{
    internal static void Validate(BankedRamProfileV1 profile, string output,
        string clockDomain, IReadOnlyList<HwPortContract> ports, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(ports);
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(clockDomain) || string.IsNullOrWhiteSpace(output) ||
            ports.Count != 7 || ports.Any(p => p is null) ||
            ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != 7)
            throw new InvalidDataException("Invalid banked RAM clock domain or port set.");
        // Encode reuses the draft reader's identifier, collision and bank checks.
        _ = BankedRamProfileReaderV1.Encode(profile, token);
        if (output == profile.Id)
            throw new InvalidDataException("RAM output conflicts with its node ID.");
        // Reuse the reader's identifier and reserved-word checks for the output.
        _ = BankedRamProfileReaderV1.Encode(profile with { Id = output }, token);
        void Require(string name, HwPortDirection direction, HwSignalKind kind, int width)
        {
            token.ThrowIfCancellationRequested();
            HwPortContract? port = ports.SingleOrDefault(p => p.Name == name);
            if (port is null || port.Direction != direction || port.Kind != kind ||
                port.Type != new HwBitVectorType(width) ||
                (kind == HwSignalKind.Clock ? port.ClockDomain != clockDomain :
                    port.ClockDomain is not null && port.ClockDomain != clockDomain))
                throw new InvalidDataException("Banked RAM port does not match the required profile.");
        }
        Require(profile.Clock, HwPortDirection.Input, HwSignalKind.Clock, 1);
        Require(profile.ReadAddress, HwPortDirection.Input, HwSignalKind.Data, 16);
        Require(profile.ReadEnable, HwPortDirection.Input, HwSignalKind.Data, 1);
        Require(profile.WriteAddress, HwPortDirection.Input, HwSignalKind.Data, 16);
        Require(profile.WriteData, HwPortDirection.Input, HwSignalKind.Data, 8);
        Require(profile.WriteEnable, HwPortDirection.Input, HwSignalKind.Data, 1);
        Require(output, HwPortDirection.Output, HwSignalKind.Data, 8);
        token.ThrowIfCancellationRequested();
    }
}
