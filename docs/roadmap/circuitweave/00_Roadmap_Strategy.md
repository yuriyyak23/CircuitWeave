# Manifest-first, golden-preserving delivery

**CircuitWeave Roadmap v0.2** · engineering plan, not completed functionality.

## Goal and scope

Implement the three authority boundaries before synthesis. Whitebook v0.2 scope is design; every milestone ships diagnostics, negative tests, deterministic artifacts and evidence.

## Tasks and dependencies

P0 identify source/SDK → P1 manifest → P2 intent/resolver → P3 scalar import → P4 HWIR/components → P5 CIRCT → P6 independent proof → P7 clocked scheduler → P8 IP/SRF → P9 CPU scalar slice → P10 FPGA pilot.

## Acceptance / no-go

No green release on lint only; each gate has distinct source hashes, commands, exits and coverage.

See [Whitebook](../../whitebook/README.md), [ADRs](../../adr/README.md), [source evidence](../../sources/README.md).
