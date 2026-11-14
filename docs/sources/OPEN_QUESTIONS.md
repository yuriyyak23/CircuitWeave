# Unresolved engineering questions (fail-closed)

- Exact source assembly identity and owned body closure for internal `ScalarAluOps.AddWord`.
- Which official SDK 11 build is selected after RC2; lock Roslyn and package versions separately.
- Exact clock/reset/stall semantics of MicroOpScheduler.GlobalCycleCounter.
- Fixed packed representation of MicroOp nomination and scoreboard entries.
- SRF memory geometry, read/write ports, collision policy, writeback/eviction and byte enables.
- CPU retire/memory visible observables and permissible stuttering/latency adaptations.
- CIRCT pinned executable version, dialect surface, pass options and SystemVerilog validity.
- External IP license, source dependencies, target-specific wrappers and proof evidence.
- C#15 host feature qualification against separately versioned restricted synthesis language.

No unknowns silently default to success.
