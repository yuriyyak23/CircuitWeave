# External provider contract scaffold

Current execution/qualification boundaries: [STATUS](../../current/STATUS.md). External-tool profile, executable hash, candidate output, verified proof, signed receipt and physical signoff are distinct. No current native isolation or end-to-end qualification is implied by this index.

**Цель:** архитектурная карта новых декларативных extension points для существующих .NET 11 проектов CircuitWeave. Только C# интерфейсы, records и README; никаких реализаций, DI, загрузки tools, mock success и изменения текущего HWIR/verification semantics.

Входные требования: [external-tool adoption roadmap](../../roadmap/circuitweave/09_External_Tool_Adoption_2026-11-10.md). Предыдущие механизмы сохраняются: `IHardwareToolBridge`, `HardwareBindingEvidenceGate`, `IHardwareVerificationLadder`, `IpLocalManifestCodec`, `CirctScalarCandidateEmitter`.

| Владелец | Новая область | Для чего |
|---|---|---|
| ToolBridge | `ToolBridge/External` | capability projection, action plans, output identities |
| Backend.Circt | `Backend.Circt/External` | slang/Surelog/Verible read-only diagnostics |
| Verification | `Verification/External` | simulation/formal/EQY/MCY raw report observations |
| IP | `IP/External` | FuseSoC/Bender, PeakRDL/RgGen, PULP/OpenTitan imports |
| Orchestration | `Orchestration/External` | Edalize flow plans, nextpnr/OpenROAD/STA reports |
| Frontend.Roslyn | `Frontend.Roslyn/External` | SharpHDL/SME/Quokka/ROHD candidate exports |
| Visualization.Publishing | `Visualization.Publishing/External` | immutable publication descriptors for Studio |

Выбор двух разных полей `fooDigest` не означает криптографической верификации bytes; будущий проверяющий обязан сравнивать реальные данные. Отсутствует единая новая схема JSON/REST/IPC: её следует определить после PoC, не менять существующие форматы без версионирования.

**Статус:** declarations-only / not run / no hardware qualification.
