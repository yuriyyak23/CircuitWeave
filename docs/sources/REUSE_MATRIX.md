# HybridCPU compiler reuse matrix

| Existing owner | Reuse | Never infer |
|---|---|---|
| Roslyn companion | source ownership, deterministic PE/PDB patterns | arbitrary C# synthesis |
| BodyWorld / Restricted CIL | exact body/reference identity, typed CFG/SSA concepts | hardware clock cycles |
| KernelNoHeapAnalyzer | initial forbidden-language patterns | full no-state/alias/fault proof |
| Source maps / static contracts | provenance, identities, hashes | dependency PDB as primary |
| LLVM SemanticMapping | explicit Lossless/VerifiedHelper/Unsupported/Unknown pattern | LLVM-to-RTL equivalence |
| VLIW bundler/scheduler/RA | architectural oracle and ISA facts | synthesis resource scheduling |
| ISE CloseToHSL | independent functional oracle | cycle accuracy of all .NET object behaviors |

Keep CircuitWeave standalone; use a separately authorized HybridCPU adapter rather than adding dependencies to the Golden CPU repo.

The current Core-owned semantic request factory consumes capture bytes and typed intent; Studio invokes it without reproducing admission semantics. Generator inputs require attached output or a signed zero-output observation (`CWHLS1017` on absence). These rules do not upgrade a reused source to independently verified RTL. See [HLS progress and gaps](../implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md).
