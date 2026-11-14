# G5a: independent scalar operation evaluator (not RTL verification)

Base: `main` be8a63b86e12911a6ce57952709e294ea0ce9d5e.

| Method | Requirement | Implementation | Test | Acceptance |
|---|---|---|---|---|
| `HwScalarReferenceEvaluator.Evaluate` | deterministic bit-precise reference semantics | BigInteger with width masks and typed bit patterns | wrap, not, bitcast, ext | reference evaluation only |
| `Evaluate` | fail closed on unsupported timing/fault/4-state/overflow | exact operand count/type/sign/width, typed HWV0500–0502 refusals | wrong width, negative bits, checked overflow, unknown op | no silent defaults |
| `AddWordFromOps` synthetic test | C# unchecked 32-bit wrap and sign-extension | 64→32 trunc, add, signed bitcast, sext, unsigned bitcast | 100 adversarial pairs + 4096 deterministic random pairs | **not original Golden compilation** |
| Golden C# oracle | compile pinned real Golden ISE | **not implemented** | NOT RUN | NO-GO |
| RTL simulator/formal | independent C#↔RTL ladder | **not implemented** | NOT RUN | NO-GO |

This evaluator is an independently implemented 2-state mathematical reference semantics, not an RTL emulator. It deliberately does not admit source bindings, clocked state, X/Z, memory, channels or CPU retire traces. A successful synthetic C# differential fixture does not qualify any generated RTL or complete HybridCPU-v2.

CI: .NET 11 restore/build and executable deterministic smoke; no dotnet test project, CIRCT, Verilator or formal tools run.
