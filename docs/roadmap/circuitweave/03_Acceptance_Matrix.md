# Acceptance and refusal gates

**CircuitWeave Roadmap v0.2** · engineering plan, not completed functionality.

## Goal and scope

BIND001 schema; BIND002 wrong signature; BIND003 wrong assembly; BIND004 missing owned body; BIND005 attribute conflict; BIND006 stale digest; BIND007 blocked refuses. ALU001 AddWord golden comparison; ALU002 wrap/sign extreme; ALU003 injected bug detected; ALU004 unsupported Math.Sqrt refused. SEQ001 counter, SEQ002 driver/reset, SEQ003 MicroOp[] refusal. MEM001/2 SRF port/RDW. IP001/2 timing/license. CPU001 typed-slot, CPU002 SMT, CPU003 lane6. REPRO001 deterministic. SDK001/4 pinned compatibility.

## Tasks and dependencies

Mandatory: no accepted RTL without exact symbol/body proof and source+toolchain+IR/evidence bindings. Use independent C# oracle, RTL simulator, formal where feasible, retire/memory traces for CPU.

## Acceptance / no-go

This original v0.2 scaffold statement was historical. P00 now checks a pinned two-method Golden projection against Icarus sampled vectors with mutation; P07 adds a bounded combinational formal adapter. Neither proves whole Golden ISE/CPU or accepted RTL.

See [Whitebook](../../whitebook/README.md), [ADRs](../../adr/README.md), [source evidence](../../sources/README.md).

## P15 source-snapshot qualification

[Updated source-anchored requirements matrix](P15_Traceability.md) distinguishes implemented bounded P00–P14 candidate/test adapters from blocked CPU, independent target and normative completeness gates. Do not promote build, selected vector, synthesis, or PR merge metadata into independent equivalence.
