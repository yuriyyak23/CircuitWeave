# P12 post-merge audit — contract safety and evidence (2026-11-10)

## Provenance and write ownership

- Original PR: https://github.com/yuriyyak23/CircuitWeave/pull/19, merged
  2026-11-10, merge commit `2099ab18ee8915a9334e1ff76f27fd3ebead3b63`.
- Audit start: live `main` at `85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e`.
- Frozen Golden source is read-only:
  `6946ccab9d888f7dae0a4d8e18480f436138acd9`.
  Verified `MicroOpScheduler.cs` `SMT_WAYS=4`, `NUM_PORTS=16`, intra-core
  `MicroOp?[] _smtPorts`, inter-core `MicroOp?[] _ports`;
  `StreamRegisterFile.cs` uses mutable `RegisterEntry[]`, per-entry
  `byte[]`, register count from constructor, nominal default of eight.
  These are software structure observations, **not RTL ABI or timing proofs**.
- Changes restricted to `src/CircuitWeave.HybridCPU/**`,
  `tests/CircuitWeave.P12.HybridCpu.Contracts/**`,
  `.github/workflows/cw-p12-hybridcpu.yml` and
  `docs/implementation/P12_*.md`. No other pool, Golden or Studio edits.

## Findings → fixes → regression

| Finding in original P12 | Real counterexample | Corrected method | Test / gate |
|---|---|---|---|
| A retired LSU lane4/5 can self-classify `IsMemoryOperation=false` and suppress its memory effect without diagnostics | lane 4, `HasMemoryEffect=false`, `IsMemoryOperation=false` passes | `HybridCpuArchitecture.ValidateRetireTrace`: lane role independently requires operation classification and memory effect | Negative false classification with/without memory flag; existing memory/trap mutation retained |
| Vacuously clean empty retire data can be mistaken for qualification | empty enumerable returns no diagnostics | `ValidateRetireTrace` returns `CW-P12-RETIRE-004` | Empty trace negative, 4-context positive |
| Unbounded or infinite lazy enumeration can consume arbitrary time/resources | `IEnumerable` with no last item | `ValidateRetireTrace` caps metadata inspection at 8192 records, `CW-P12-RETIRE-005` | Exactly 8192 valid observations PASS; infinite producer terminates with code |
| Contract ID helpers invent plausible `lane.-1`, `lane.8`, and `effect.unsupported` | invalid indices / undefined enum value | `HybridCpuContractIds.Lane/Effect` throw typed refusal `CW-P12-ARCH-007` | Negative IDs -1, 8, unknown effect enum |
| Mutation and malformed descriptor coverage not complete | default immutable arrays and trace sampling over only two SMT contexts | Validator already rejects default arrays; expanded tests explicitly exercise it and all 4 contexts | Default lanes/effects/schedule rejection; 4-way interleave |
| Report omits counter adapter and originally successful solution CI | existing `GlobalCycleCounterAdaptedComponent`; PR #19 CI green | Revised `P12_HybridCpu_Contract_Inventory.md` | Documentation review, source links |
| Dedicated P12 CI uses Node 20 deprecation-prone floating action tags | `checkout@v4`, `setup-dotnet@v4` emitted Node 20 warning | `cw-p12-hybridcpu.yml` uses immutable v5 commit SHAs for Node 24 and a 20-minute job ceiling | Dedicated workflow run on the correction PR |

**Important**: This is a *metadata invariant and refusal* patch. Even nonempty
ordered metadata are caller-provided and are **not** independently authenticated
Golden retire traces. The budget is an inspection limit, never a CPU trace
coverage/qualification threshold. Other lane classes retain the explicit
`IsMemoryOperation` flag because DMA/MatrixTile and branch/system have mixed
behavior; there is no inferred hardware timing or hidden packed layout.

## Exact runnable commands

```bash
git fetch origin main
git diff --name-only origin/main...HEAD
dotnet --info
dotnet restore tests/CircuitWeave.P12.HybridCpu.Contracts/CircuitWeave.P12.HybridCpu.Contracts.csproj
dotnet build tests/CircuitWeave.P12.HybridCpu.Contracts/CircuitWeave.P12.HybridCpu.Contracts.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P12.HybridCpu.Contracts/CircuitWeave.P12.HybridCpu.Contracts.csproj -c Release --no-build
dotnet restore CircuitWeave.slnx
dotnet build CircuitWeave.slnx -c Release --no-restore
```

**Actual execution:**
- Original PR #19: [P12 contract CI green](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42748684998) and
  [whole-solution CI green](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42748684997).
- New post-merge audit PR: CI run URLs, exact SDK version, test counts,
  head SHA, warnings and any correction cycles are recorded in its PR body
  after the provider completes each check. The P12 workflow uses pinned
  `actions/checkout` v5 SHA `fbc6f3992d24b796d5a048ff273f7fcc4a7b6c09` and
  `actions/setup-dotnet` v5 SHA `26b0ec14cb23fa6904739307f278c14f94c95bf1`,
  both verified as Node24 actions at the selected revisions.
- Executor local `dotnet`: **NOT RUN** (no SDK). `dotnet test`: **NOT RUN**
  (this is a runnable smoke console, not an xUnit/test-host project).
  Real CIRCT/FPGA/ASIC/independent cycle-retire equivalence: **NOT RUN**.
  A green host build or bounded metadata test is not an accepted RTL binding.

## Qualification status

**GO** for improved immutable lane/SMT/state *description* and bounded
fail-closed metadata refusal, conditional on new PR CI.

**NO-GO** for clocked counter, scheduler arbitration, SRF RAM geometry,
CPU implementation, full formal proof or accepted/verified CPU RTL.

Unresolved serial gates: INT-07 (counter), INT-08 (nomination/scheduler),
INT-09 (SRF exact memory semantics), INT-10 (CPU scalar slice),
INT-11 (SMT/LSU/DMA/MatrixTile). Golden source is not changed.
