# G1b: deterministic bindings lock snapshots

Baseline: `main` 1c3add6d753316483bf801750a826026d621162d, Golden unchanged.

**Normative comparison:** Whitebook v0.2 §15.2 source/contract/implementation/evidence ownership; §15.3 no automatic promotion of `proposed` and stale evidence; §15.4 steps 0-2 and 8; §15.6 invalid source/overload/body; §15.7 domain-keyed deterministic SHA-256; ADR-0010; Roadmap BIND-002..007. The abbreviated repository Whitebook is not a substitute for the complete ZIP.

## Method → requirement → implementation → test → acceptance

| Method | Requirement | Implementation | Test | Go/No-Go |
|---|---|---|---|---|
| `HardwareBindingLockWriter.CreateLock` | reproducible source/contract/target lock | `HardwareBindingLockCodec.Create`; domain-separated hashes, stable binding order | `CircuitWeave.Bindings.Lock.Smoke` replay | Go only for lock *snapshot*, not proof |
| `RequireIdentity` | exact repo/commit/assembly/path/type/member/return/params/arity and source/symbol hashes | explicit equality and SHA-256 constraints, mismatch HWB0202/HWB0002 | changed assembly and source digest | Must reject both |
| `RequireContract` | admitted typed hardware semantics | ports/width/clock/latency/II/overflow/signedness and module-kind checks | changed latency | Not a full HWIR validator |
| `ComputeToolchainDigest` | SDK/profile/backend drift invalidates | canonical SHA-256, pinned target cross-check | mutated SDK/target | Must refuse stale lock |
| `CanonicalJson` / `Parse` | canonical lock bytes and strict schema | sorted fields/bindings, reject duplicate, unknown and malformed fields | deterministic roundtrip and malformed lock | Stable digest; malformed refuses |
| `RequireCurrent` | source/closure/implementation/target drift stale | rebuild and compare canonical snapshot; HWB0206 | mutation tests | No implicit evidence carryover |
| `HardwareBindingResolver.Resolve` | exact owned Roslyn source/body closure | **Not implemented** (explicit refusal) | Not run | No-Go for Golden identity |
| `HardwareBindingEvidenceGate.Evaluate` | independent hash-linked proof | **Not implemented** (explicit refusal) | Not run | No-Go for verified/accepted RTL |

## Boundary and caveats

- A lock requires independently admitted `BindingResolutionResult`, matching full normalized `Binding`, explicitly supplied `HwSourceSymbolIdentity` SHA-256 and `HwSourceClosure` hashes. Merely declaring these values **does not prove** the owning compiler assembly, helper bodies or source closure. The synthetic smoke fixture asserts fake admissions on purpose to verify lock behavior, not actual admission.
- No authoring-only hash, `status=verified` string, or successful `dotnet build` authorizes accepted RTL.
- `hwbindings.lock/v0.1` represents the lock **format**, not a replacement for the authoring `hwbindings/v0.2` schema. A future v0.3 manifest will need explicit DTO/schema migration and proof tests.
- No direct CLI `binding resolve` or `rtl emit` added. Both remain blocked.
- Required independent gates: source body verification; Roslyn IOperation/CFG effect analysis; typed HWIR semantic validator; CIRCT; simulation and Golden differential/formal evidence; stale evidence gate.

## Real verification

GitHub Actions `net11-scaffold` runs `dotnet restore CircuitWeave.slnx`, `dotnet build ... --configuration Release` and the synthetic lock smoke with positive, negative and deterministic replay checks. Check the current run result. Local `dotnet`, CIRCT, Verilator, Yosys and formal were not available in authoring environment. `dotnet test` is not run because this is a standalone executable smoke.

**G1b Go:** independent .NET 11 CI passes and mutations reject. **G1c No-Go:** a real exact resolver and owned body closure are not yet implemented.
