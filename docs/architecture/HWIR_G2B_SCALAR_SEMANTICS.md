# G2b: bounded scalar combinational semantic admission

Base: main `be8a63b86e12911a6ce57952709e294ea0ce9d5e`.

| Method | Requirement | Implementation | Test | Acceptance |
|---|---|---|---|---|
| `ScalarCombinationalHardwareIrValidator.Validate` | fail closed on unstructured HWIR | preflight + profile/contract/origin checks | missing source/contract/profile | valid candidate only |
| `Validate` operation table | exact width, signedness, overflow, 2-state | restricted add/sub/bitwise, trunc/sext/zext/bitcast | wrong extension, unknown opcode, checked overflow | no inferred casts |
| `HwOutputDriveNode` | explicit single output driver | output-port assignment, exact type, exactly one driver | missing/duplicate drive | no implicit output |
| `Validate` candidate digest | deterministic serialization for admitted scalar subset | domain-separated SHA-256 of typed fields and sorted nodes | replay test | not proof digest |
| `FailClosedHardwareIrValidator` | full HWIR semantics | still unsupported | NOT tested as scalar success | **No-Go** |
| Golden/CIRCT/RTL verification | end-to-end C# ↔ RTL proof | **not implemented** | NOT RUN | **No-Go** |

The accepted `HwValidatedDesign` is a restricted **scalar hardware semantics candidate**, not evidence of Golden body ownership, correct lowering, or SystemVerilog equivalence. Stateful nodes, IP, four-state, clocks, memory and implicit output drives are refused. No synthetic fixture may be promoted to an accepted CPU.

CI runs `dotnet restore`, `dotnet build`, and executable positive/negative deterministic smoke. Formal, CIRCT, Verilator and `dotnet test` are not run by this PR.
