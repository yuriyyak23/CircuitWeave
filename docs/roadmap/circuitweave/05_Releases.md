# Release gates

**CircuitWeave Roadmap v0.2** · engineering plan, not completed functionality.

## Goal and scope

R0 contracts + docs + compilable skeleton (this PR); R1 binding and exact identity; R2 scalar RTL with independent evidence; R3 clocked counter/scheduler; R4 memory provider + SRF; R5 scalar CPU slice; R6 FPGA pilot. Do not conflate architectural scaffold with functionality.

## Tasks and dependencies

Each release records exact source SHA, SDK, package/Roslyn versions, inputs, outputs, commands, exit codes, proof scope, faults/negative cases and hardware target. Failed attempts remain failures.

## Acceptance / no-go

Full CPU and ASIC qualification explicitly out of scope for R0–R6.

See [Whitebook](../../whitebook/README.md), [ADRs](../../adr/README.md), [source evidence](../../sources/README.md).
