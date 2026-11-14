# G3a: Roslyn scalar IOperation effects preflight (not lowering)

Base `main`: `be8a63b86e12911a6ce57952709e294ea0ce9d5e`. Golden ISE unchanged.

| Method | Requirement | Implementation | Test | Acceptance |
|---|---|---|---|---|
| `RoslynScalarEffectPreflight.Analyze` | fail closed on C# operators | IOperation visitor with explicit admitted nodes | synthetic AddWord/SignExtendWord shape | preflight only |
| `Analyze` | only scalar values, no heap | integral scalar type check, reject allocations/unknown expressions | array/strings/async negatives | HWR0400/HWR0407 |
| `Analyze` | exact helper calls | require static nonvirtual same-assembly source bodies | helper accepted, System.Math refused | HWR0403 |
| `Analyze` | wrap overflow and casts | reject IsChecked, user-defined conversions and overloaded/mixed-width operators | checked arithmetic/conversion | HWR0404/HWR0405 |
| CFG/effect proof | complete path-sensitive temporal/side-effect analysis | **not implemented** | **not run** | NO-GO |
| Full Golden binding | exact transitive Golden closure | **not implemented** | **not run** | NO-GO |
| C#→HWIR lowering | construct validated HWIR | **not implemented** | **not run** | NO-GO |

This class returns `RoslynScalarEffectResult`, **not** an authoritative `HardwareAdmissionReport` or accepted `HwDesign`. It never synthesizes code. The narrow visitor does not prove definite assignment, CFG semantics, aliasing, polymorphic effects, exception behavior or functional equivalence. A successful preflight is only a candidate research signal.

GitHub Actions invokes .NET 11 restore/build and executable negative/deterministic smoke. `dotnet test`, CIRCT, RTL simulation and formal are not run.
