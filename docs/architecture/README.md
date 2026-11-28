# CircuitWeave architecture

**Authority:** reviewed Golden is reference oracle; attributes express intent; manifest binds exact source to contract; lock pins resolved inputs; HWIR defines hardware semantics; independent verification owns acceptance. HardwareBridge and Studio are not hardware authority.

## Imported C# HSL source immutability

Imported C# HSL source trees are read-only inputs to CircuitWeave. This applies to every imported model, including `C:\Users\Yuriy\Desktop\HybridCPU ISE`: do not modify its source files, including to add hardware attributes or partial declarations. Additional hardware intent, timing and other metadata belong in separate CircuitWeave-owned companion `sealed` classes and/or external configuration files (for example JSON, YAML or TOML), bound to the exact source identity and tracked with provenance. A metadata declaration does not by itself prove a hardware contract; validation and independent evidence remain required. The particular configuration formats and their loaders must not be claimed as implemented solely by this requirement.

[Current implementation and blockers](../current/STATUS.md) · [Compatibility](../current/COMPATIBILITY.md).

The following is the **target pipeline**, not an end-to-end production claim. Production CIRCT emission refuses HWC0709.

```mermaid
flowchart TB
  G[Golden ISE — read-only] --> R[Exact source resolver]
  A[Attributes — intent] --> B[Binding manifest + lock]
  B --> R
  R --> F[Fail-closed Roslyn]
  C[HwComponent — independent composition] --> E[Bounded structural elaboration]
  F --> H[Portable typed HWIR]
  E --> H
  H --> V[HWIR validation]
  V --> IP[Provider-based external IP / templates]
  V --> CIRCT[CIRCT CLI backend]
  IP --> CIRCT
  CIRCT -. candidate only .-> SV[SystemVerilog]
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
