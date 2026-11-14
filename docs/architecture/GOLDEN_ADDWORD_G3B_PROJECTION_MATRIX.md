# G3b: pinned Golden AddWord → Roslyn operations → typed HWIR candidate

Base: main `2942df201b4d838600bf1133e9e61f570a57cf4f`.

Golden immutable commit: `6946ccab9d888f7dae0a4d8e18480f436138acd9`.
Original Golden path: `HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs`.
Original Git blob SHA-1: `c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc` (Git object identity, not SHA-256 proof).
CI separately checks checkout SHA and Git blob before testing; compiler checks original raw Git blob bytes and reports a separate original source SHA-256.

| Method | Requirement | Implementation | Test | Go / No-Go |
|---|---|---|---|---|
| `GoldenAddWordCandidateCompiler.Compile` | Exact fixed Golden source and manifest selector | Git blob pin, binding/profiles/cases, exact AST extraction | raw mutation, commit/signature/status/overflow negatives | Go: source projection only |
| Roslyn selector | exact symbol/overload | projection assembly, method source SHA256/symbol digest | exact `AddWord(ulong,ulong)` | projection not original PE |
| Owned closure | exact helper dependency with available body | bounded `AddWord→SignExtendWord` enumeration | exactly 2 method bodies | no other CPU methods asserted |
| Scalar `IOperation` effects | reject heap, checked casts, unsupported operations | preflight both methods; expression-bodied helper accepted only at owned syntax root | positive and source-mutation refusals | CFG/side-effect proof incomplete |
| `BoundedAddWordOperationLowerer` | actual Roslyn-based width/signedness lowering | temporaries, unchecked uint add, U64→U32 trunc, U32→I32 bitcast, I32→I64 sext, I64→U64 bitcast | exact ordered operation sequence | no general C# lowering |
| `ScalarCombinationalHardwareIrValidator` | validated typed candidate | explicit port/output driver, zero latency, exact contract | 2-state typed validation and deterministic digest | not accepted RTL |
| Independent projection C# oracle | source-runtime vs lowered HWIR | emit exact original AST methods as isolated .NET assembly; compare separate HWIR interpreter | 100 boundary + 8192 seeded vectors | not full Golden CPU assembly |
| CIRCT / SystemVerilog / RTL formal | independent end-to-end equivalence | **not in G3b** | **not run** | **No-Go** |

The projection includes **only the two original, unchanged method ASTs**. The rest of original `ScalarAluOps.cs` contains CPU-specific references and is not claimed to compile as a standalone complete Golden assembly. The compiled projection has an explicit assembly name `CircuitWeave.Golden.AddWord.Projection`, not the actual Golden PE. Git provenance and method body evidence do not prove the original Golden build's complete compilation options, referenced assembly fingerprints, or externally visible CPU behavior.

No `bindings.lock` verified promotion; entry remains `proposed`. Successful `HwValidatedDesign` is an internal scalar **candidate**, never accepted RTL. Separate RTL generation and Verilator/formal verification required.
