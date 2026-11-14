# G2a structural HWIR preflight — NOT semantic HWIR acceptance

Base: `main` fedad52b3bff56fc2beac06d152b38c2f9eddd88 (Roslyn exact-selector already merged). Golden remains untouched.

| Method | Requirement | Implementation | Test | Go / No-Go |
|---|---|---|---|---|
| `HardwareIrStructuralPreflight.Check` | hwir/v0.1 module/top identity | exact schema, module/port/node/instance IDs and unique namespaces | malformed schema/top/duplicate ID | Go structural preflight only |
| `Check` | widths and constants | bound positive widths and 2-state bit patterns | zero width, injected X | Refuse HWI0102/HWI0104 |
| `Check` | reference graph | dangling operand/clock/port rejection | mutation on operation/register/instance | Refuse HWI0105/HWI0107/HWI0108 |
| `Check` | graph cycles | DFS on combinational dependencies and instance hierarchy | self-dependent add and recursive module | Refuse HWI0109 |
| `FailClosedHardwareIrValidator.Validate` | real typed semantic HWIR validation | **Unimplemented (remains fail-closed)** | smoke asserts NotImplementedException | **No-Go** |
| `CanonicalHwirSerializer`, CIRCT, Golden equivalence | complete semantic/canonical/proof path | **Unimplemented** | Not run | **No-Go** |

This API returns `HwStructuralPreflightResult`, **not** `HwValidatedDesign`; successful structural checks do not prove opcode width/sign/overflow rules, driver uniqueness, four-state semantics, clock/reset, memory collision, external IP compatibility or C#↔RTL equivalence. It is intentionally not wired as an acceptance authority in Orchestration.

The smoke project is executed by a **separate GitHub Actions workflow** `hwir-structural-preflight.yml` to avoid conflicts with the active G1b/G1d PRs' solution and CI edits. It is not yet inserted into the main solution file; the independent workflow uses the pinned .NET 11 SDK. Go only if that workflow passes and negative cases refuse.
