namespace CircuitWeave.EXT02.Tests;

/// <summary>
/// Third-party style combinational C# reference; not the Golden AddWord slice.
/// Admission into HWIR is a declared fixture in Program.cs, not Roslyn proof.
/// </summary>
public static class IndependentScalarFixture
{
    public static ushort Compute(sbyte signedByte, ushort mask) =>
        unchecked((ushort)((short)signedByte ^ (short)mask));
}
