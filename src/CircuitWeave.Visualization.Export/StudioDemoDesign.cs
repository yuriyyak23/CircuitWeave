using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Visualization.Export;

/// <summary>
/// Synthetic, data-only fixture for exercising the Studio interchange.
/// No Golden source, RTL synthesis, CIRCT execution or equivalence is implied.
/// </summary>
public static class StudioDemoDesign
{
    public static HwDesign Create() => new(
        CircuitWeaveContractVersions.Hwir,
        "scalar_demo",
        [
            new HwModule(
                "scalar_demo", "synthetic_scalar_add",
                [
                    new HwPortContract("a", HwPortDirection.Input, new HwBitVectorType(32)),
                    new HwPortContract("b", HwPortDirection.Input, new HwBitVectorType(32)),
                    new HwPortContract("result", HwPortDirection.Output, new HwBitVectorType(32))
                ],
                [
                    new HwOperationNode(
                        "sum", "add_wrap32", ["a", "b"],
                        new HwBitVectorType(32), HwOverflowMode.Wrap)
                ],
                []
            )
        ],
        new HwToolchainIdentity(
            "11.0.100-rc.2.26504.105", "15.0", "hwp-scalar-v1", "none"),
        []);
}
