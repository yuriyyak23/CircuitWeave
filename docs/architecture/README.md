# CircuitWeave architecture

**Contract hierarchy:** Golden C# ISE oracle → external source/attributes manifest → fail-closed Roslyn HW frontend / Reactor-inspired component elaboration → immutable portable HWIR → validated IP/provider linker and CIRCT backend → independent verification ladder.

```mermaid
flowchart TB
  G[Golden ISE — read-only] --> R[Exact source resolver]
  A[Attributes — intent] --> B[Binding manifest + lock]
  B --> R
  R --> F[Fail-closed Roslyn]
  C[HwComponent — independent composition] --> E[Deterministic elaboration]
  F --> H[Portable typed HWIR]
  E --> H
  H --> V[HWIR validation]
  V --> IP[Provider-based external IP / templates]
  V --> CIRCT[CIRCT CLI backend]
  IP --> CIRCT
  CIRCT --> SV[SystemVerilog]
  G --> PROOF[Independent verification ladder]
  SV --> PROOF
  PROOF --> EV[Versioned evidence / no acceptance on failure]
  O[Orchestration — stage coordinator] -.-> R
  O -.-> F
  O -.-> CIRCT
  O -.-> PROOF
  TB[ToolBridge — pinned external processes] -.-> CIRCT
  TB -.-> PROOF
```

[Dependency and API boundaries](dependencies.md) · [Toolchain and version policy](toolchain.md) · [ToolBridge and orchestration](ToolBridge_And_Orchestration.md) · [Status and refusal](status-and-proof.md).

The v0.2 Whitebook is an architecture adaptation, not a claim that the complete compiler exists. See [chapters](../whitebook/README.md).

## Audit and hierarchy-aware passes

- [Architectural audit with gap register](AUDIT_2026-11-10.md)
- [LiveHD-inspired deterministic pass planning](Pass_Planning_LiveHD.md)
- [Master implementation prompt](../prompts/IMPLEMENTATION_MASTER_PROMPT_RU.md)

## CircuitWeave-Studio integration

- [Read-only Studio interchange / artifact contract](Studio_Interchange.md)

- [Studio compiler TODO implementation matrix (CW-STUDIO-01–10)](STUDIO_COMPILER_TODO_IMPLEMENTATION.md)
