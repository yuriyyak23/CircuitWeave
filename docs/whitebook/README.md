# Whitebook v0.2 — CircuitWeave architecture adaptation

Current code/qualification status is maintained in [STATUS](../current/STATUS.md); the adaptation does not supersede approved wire contracts or independent evidence rules. Proposed ADRs are not approved by being listed.

This folder records short adaptations of the v0.2 design material originally prepared for the HybridCPU hardware-compiler effort. It describes architectural intent, not a feature-by-feature implementation inventory. CircuitWeave also targets bounded general C# hardware sources; HybridCPU Golden semantics are authoritative for the corresponding CPU-specific comparison, not all projects. See [current status](../current/STATUS.md) and the [C# HLS producer contract](../csharp-hls-producer.md) for dated implementation and candidate-route boundaries.

Design rule: **Attributes = intent; Bindings Manifest = checkable source/implementation mapping; HwComponent = structural elaboration; HWIR = hardware semantics; independent verification gates acceptance.** The rule does not make every described feature implemented or qualified, nor does it require a bindings manifest for every candidate route.

Sections: [00_Executive_Architecture](00_Executive_Architecture.md) · [01_Goals_and_Boundaries](01_Goals_and_Boundaries.md) · [02_Reactor_Inspired_DSL](02_Reactor_Inspired_DSL.md) · [03_Component_Model](03_Component_Model.md) · [04_Frontend_and_Admission](04_Frontend_and_Admission.md) · [05_HWIR_Specification](05_HWIR_Specification.md) · [06_Passes_and_Backend](06_Passes_and_Backend.md) · [07_IP_Providers](07_IP_Providers.md) · [08_HybridCPU_Migration](08_HybridCPU_Migration.md) · [09_Verification](09_Verification.md) · [10_Tooling_and_Artifacts](10_Tooling_and_Artifacts.md) · [11_Capabilities_and_Restrictions](11_Capabilities_and_Restrictions.md) · [12_Module_Contracts](12_Module_Contracts.md) · [13_Architecture_Decisions](13_Architecture_Decisions.md) · [14_Attributes_and_Intent](14_Attributes_and_Intent.md) · [15_Bindings_Manifest](15_Bindings_Manifest.md) · [16_NET11_CSharp15](16_NET11_CSharp15.md) · [17_Golden_ISA_Boundary](17_Golden_ISA_Boundary.md) · [18_Authoring_and_Resolution_Pipeline](18_Authoring_and_Resolution_Pipeline.md).

Source baseline: https://github.com/yuriyyak23/HybridCPU-v2/commit/6946ccab9d888f7dae0a4d8e18480f436138acd9 . This repository does not vendor the Golden ISE or claim FPGA/ASIC qualification.

Large logs, proof payloads and evidence may be stored outside Git. Missing files alone are not evidence of failure; an inaccessible or unvalidated proof cannot establish a verified claim. Record its scope, exact subject and digest, and report it as unavailable or unassessed until independently checked.

## P15 normative provenance

The 19 numbered repo pages are **short architectural adaptations**, not confirmed complete normative v0.2. Each chapter's original parity is `UNVERIFIED_MISSING_SOURCE`. See [normative gap](../architecture/NORMATIVE_GAP_P15.md) and [versioned requirement-to-method coverage](../roadmap/circuitweave/P15_Traceability.md). Scalar Golden AST candidates, RTL backend and verification adapters do not imply whole CPU equivalence.
