# Unresolved engineering questions (fail-closed)

- Qualify the exact source assembly identity and owned body closure for `ScalarAluOps.AddWord` in the intended Golden compilation; bounded candidate evidence does not establish general admission.
- Core pins stable SDK `11.0.100`; Golden's reviewed snapshot pins RC2. Establish an approved cross-repository toolchain and independently locked Roslyn/package identities before claiming equivalence.
- Exact clock/reset/stall semantics of MicroOpScheduler.GlobalCycleCounter.
- Fixed packed representation of MicroOp nomination and scoreboard entries.
- SRF memory geometry, read/write ports, collision policy, writeback/eviction and byte enables.
- CPU retire/memory visible observables and permissible stuttering/latency adaptations.
- Extend qualification beyond the current pinned firtool 1.160.0 scalar candidate path: independently check emitted SystemVerilog and the wider dialect/pass surface.
- External IP license, source dependencies, target-specific wrappers and proof evidence.
- C#15 host feature qualification against separately versioned restricted synthesis language.

No unknowns silently default to success.

For the current captured-project HLS route, live evidence and remaining installation, Studio and verification gates, see [HLS progress and gaps](../implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md).
