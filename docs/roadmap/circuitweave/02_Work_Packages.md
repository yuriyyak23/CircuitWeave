# Work packages

**CircuitWeave Roadmap v0.2** · engineering plan, not completed functionality.

## Goal and scope

WP01 source inventory; WP02 contracts; WP03 bindings lock/resolver; WP04 Roslyn scalar importer; WP05 HWIR graph and validator; WP06 pure components; WP07 CIRCT; WP08 golden/RTL simulation/formal; WP09 scheduler state; WP10 SRF memory; WP11 IP catalog; WP12 typed-slot CPU slice; WP13 DevEx/.NET11 compatibility.

## Tasks and dependencies

Owners: compiler, contracts, bindings, frontend, HWIR, components, backend, verification, timing, memory, IP, integration and release. Every work package names inputs and evidence.

## Acceptance / no-go

Every owner must submit positive, negative and deterministic tests; no implicit state mapping.

See [Whitebook](../../whitebook/README.md), [ADRs](../../adr/README.md), [source evidence](../../sources/README.md).
