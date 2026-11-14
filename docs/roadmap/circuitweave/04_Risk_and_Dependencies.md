# Risks

**CircuitWeave Roadmap v0.2** · engineering plan, not completed functionality.

## Goal and scope

High: runtime C# object graphs mistaken for hardware; temporal semantics missing; memory port and read-during-write ambiguity; unexpected semantic regression in IP wrappers; stale source/build evidence; unsupported C# intrinsic; toolchain mismatch. Medium: CIRCT dialect churn, SDK host upgrade, unqualified vendor IP licenses, FPGA timing failure.

## Tasks and dependencies

Mitigations: freeze golden hash, fail-closed admission, external state adapters, IP lock, independent differential + mutation test, bounded proof, separate FPGA and ASIC targets.

## Acceptance / no-go

No scheduling/retire correctness claims without independent evidence.

See [Whitebook](../../whitebook/README.md), [ADRs](../../adr/README.md), [source evidence](../../sources/README.md).
