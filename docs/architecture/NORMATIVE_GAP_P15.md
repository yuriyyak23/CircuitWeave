# P15 — Post-merge normative gap / source-of-truth audit

As-of source snapshot `85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e` (2026-11-10). Earlier PR #30 merged as `4e8f13a080b28ead135a4c70d2cd2d0f725c0796`, **before** the current source-tree snapshot. Its method table was pinned to `4119439...` and described subsequently merged P02–P09 implementation APIs as missing. [Updated method/test inventory](../roadmap/circuitweave/P15_Traceability.md) corrects that without treating bounded candidates as independently accepted RTL.

Original detailed normative input: `HybridCPU_HWIR_Bindings_NET11_Whitebook_Roadmap_v0.2(1).zip` — **not available**. All 19 short [repo Whitebook](../whitebook/README.md) chapters have parity `UNVERIFIED_MISSING_SOURCE`. The original full v0.2 sections, their precedence/version relationships and 12 original ADRs have not been compared or invented. The [earlier architecture audit](AUDIT_2026-11-10.md) describes its historic source SHA, not a verified status at this current source snapshot.

| Authority | Correct current scope |
|---|---|
| Attributes / manifest / lock | annotations are intent; strict v0.2 and v0.3 authoring contracts; qualified source ownership and evidence are separate |
| HwComponent / portable HWIR | deterministic explicit builder/Seal and canonical bounded validator; implicit memory/unknown clocks remain No-Go |
| Roslyn / Golden | exact AddWord+SignExtendWord AST projection, CFG/effect admission, but not full original Golden assembly/CPU |
| CIRCT / ToolBridge | pinned scalar CLI candidate emission and trusted-host tooling, never direct acceptance authority |
| Verification / Formal | independent ladder plus bounded combinational formal adapters exist, but success only within supplied targets/bounds and immutable linked evidence |
| HybridCPU / IP | typed four-SMT/eight-lane contracts and local provider qualification; scheduler, SRF, CPU and broad provider targets still blocked |
| Studio | producer candidate provenance and immutable snapshots, not Studio consumer/WinUI attestation |

ADRs define role ownership and proposed architecture; code, tests and independent proof define which portion is verified. `proposed` manifest state, generated candidate RTL, green host build, 2148 sampled vector results, bounded formal adapter, lint/synthesis, and merged PR badges do **not** establish accepted full CPU RTL. Do not conflate VLIW software scheduling and RTL cycle/retire behavior.

## Repaired stale-snapshot contract

Old P15 `validate_live` required `origin/main` SHA == pre-merge baseline, so even a docs-only merge made the previously green P15 audit stale. The updated checker verifies that the recorded baseline is an **ancestor** and the exact Git blob SHA-1 of each referenced implementation and negative test is unchanged, and reviews a branch based on the latest main. It also inventories every numbered chapter. If traced content changes, `P15E_STALE_IMPLEMENTATION` or `P15E_PAGE_DRIFT` forces a new audit; unrelated commits alone do not misrepresent already pinned source.

**GO:** versioned repository traceability following passing dedicated P15 CI. **NO-GO:** claiming full original normative parity, complete Golden CPU compilation, accepted RTL or FPGA/ASIC timing evidence.
