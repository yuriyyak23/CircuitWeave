# EXT15 — post-merge audit, fail-closed candidate qualification and E2E NO-GO

## Repository state / scope

- Reviewed original [EXT15 PR #61](https://github.com/yuriyyak23/CircuitWeave/pull/61): merged at `2026-11-10T22:53:03Z`, merge commit `b338a585ff604ff536d8353eb52ccbb07511fba8`; originally five allowlisted files.
- Fresh post-merge `main` at audit start: `dc638f025bcaf00ad0f2dfd5dfd0595ab6c0232a`. Audit fix branch: `fix/ext-cw15-postmerge-qualification-hardening`. This update changes only the original EXT15 allowlist.
- **CW02/CW03/CW05/CW14 dependencies now merged**: [EXT02 #54](https://github.com/yuriyyak23/CircuitWeave/pull/54), [EXT03 #63](https://github.com/yuriyyak23/CircuitWeave/pull/63), [EXT05 #60](https://github.com/yuriyyak23/CircuitWeave/pull/60), [EXT14 #58](https://github.com/yuriyyak23/CircuitWeave/pull/58). Their source/transport contracts are candidate/raw only, not a completed source-to-RTL evidence chain.
- Normative: `docs/roadmap/circuitweave/09_External_Tool_Adoption_2026-11-10.md`, G0–G8, original scaffold PR #49, verified P02 source lock and independent P06 ladder. No separate ToolBridge, registry, proof authority, RTL parser, new general SV semantics or Studio UI.

## Audit defects and corrections

| Severity | Original defect | Correction / remaining limit |
| --- | --- | --- |
| **High** | `Ext15CandidatePublicationPreflight` only compared `ValidatedDesign.CanonicalDigest` with a caller-supplied expected digest. Arbitrary fake 64-hex canonical identity (including preview JSON digest) with matching pin could pass the candidate integrity gate. | Re-run the existing OWN `ScalarCombinationalHardwareIrValidator` or `FailClosedHardwareIrValidator` based on profile, enforce pre-validation graph budgets, verify actual canonical digest and error-free result; `CWEXT1510` refuses forged or stale semantics. This does NOT independently authenticate the declared source origin. |
| **High** | EXT15 smoke manually constructed `new HwValidatedDesign` using SHA-256 of Studio preview bytes, then used it as the external component's candidate. That is not a HWIR semantic validation result. | Keep the unsigned HwComponent source graph as deliberately unqualified; derive a separate **explicitly declared-only** bounded scalar source origin and run the real scalar semantic validator to produce `HwValidatedDesign`. Test now refuses the original forged-preview condition and stale/mutated typed HWIR. |
| **Medium** | Post-merge docs and workflow asserted CW02/CW03/CW05/CW14 were not merged, although they now are. | Correct merged PR and adapter states, distinguish native/qualification limitations from missing merge prerequisites. |
| **Medium** | EXT15 workflow only covered older P02/P03/P04/P05/P06/P08/P13/P14 + EXT15, not the new EXT02/03/05/14 adapter protocol tests. | Include four dedicated executable managed harnesses in CI (SBY requires explicit `--unit`, EXT02 uses current source commit). Their protocol fixtures are not native proof. |
| **Medium** | No main-branch coverage on EXT15 path changes; no trace of actual managed executed tests from initial PR. | Add `push: main` for EXT15 scope and cross-trigger when merged provider implementation/test code changes. Continue explicit mandatory native NO-GO job rather than issuing a passing badge. |

## Code and publication boundary

**Non-HybridCPU design**: `ExternalMixer : HwComponent`, `lhs` and `rhs` unsigned 8-bit input, unsigned 8-bit `result = (lhs & rhs) + 3`, combinational with wrap semantics. `HwBuildContext.CreateCandidate` produces a graph with exactly three typed ports, one top module, no evidence. `HardwareIrStructuralPreflight` accepts its shape, but `ScalarCombinationalHardwareIrValidator` refuses this *bare* graph because it lacks source origin and pinned scalar profile. `HardwareElaborator.Elaborate` must fail closed. `Hw.SignExtend` explicitly refuses unsigned marker-based sign extension.

For scoped semantic testing only, the smoke adds a **self-declared and not independently checked** `HwSourceOrigin` and scalar profile to the same typed graph and calls the real `ScalarCombinationalHardwareIrValidator`. The resulting digest is a real validator digest, **not a Studio preview hash**. No Binding resolution, source bytes, symbol resolution, source closure, lock freshness, independent Golden oracle, or provider proof is simulated by this origin claim. This distinction is required to prevent test data from being mistaken for authorized hardware.

`Ext15CandidatePublicationPreflight.Inspect` is a read-only bounded candidate checker over the existing `HardwareCandidateResearchResult`. It enforces:

- Exact trust string `candidateUnqualified`, two independently provided lowercase SHA-256 pins, a valid candidate status and no error diagnostics.
- Exact seven stages in canonical order; BindingAuthorization, IndependentVerification and EvidencePromotion **NotRun**, other candidate stages Completed. No status outside that tuple can be interpreted as acceptance.
- Revalidation with OWN HWIR validators and exact canonical digest comparison **before** candidate RTL-set checking; wrong/unknown type, malformed or oversized graph, spoofed preview digest or stale identity is blocked `CWEXT1510`.
- Existing `HardwareCompilationCoordinator.ComputeRtlSetDigest` on emitted file bytes; rejects unsafe/duplicate file paths, hash mismatch, missing RTL or changed expected RTL set.
- The return value is `Blocked | CandidateOnly`, never `Accepted`. Successful semantic checks and byte hashes do not prove C# source identity or RTL behavior.

The test invokes existing `StudioSnapshotPublisher` for an **immutable `Blocked` structural-only snapshot**, never accepted publication. This uses the real semantically checked scalar result but **no independently qualified Binding or tool stage**. Existing `CirctCliBackend.EmitAsync` must still refuse accepted RTL. A rehashed semantically different RTL string may remain candidate-only, **never promoted**; actually detecting behavioral differences needs an independent simulator/formal ladder not present in EXT15.

### EXT15 assertions

| Negative / mutation case | Expected boundary |
| --- | --- |
| Wrong sign-extension request through unsigned `HwComponent` markers | Existing `HwElaborationCodes.UnsupportedConversion` refusal; no claim of native observed witness |
| Original forged preview HWIR digest + same expected pin | `CWEXT1510` semantic refusal |
| Different self-claimed canonical SHA-256 with same expected pin | `CWEXT1510` canonical identity refusal |
| Mutated unknown HWIR opcode retaining old digest | `CWEXT1510` semantic refusal |
| Stale HWIR pin / stale RTL set digest | `CWEXT1506` / `CWEXT1509` |
| RTL changed with stale file hash, empty set or parent traversal | `CWEXT1508` |
| Rehashed validly mutated RTL + matching new set pin | Remains `CandidateOnly`, `Accepted=false`; **not independently proven** |
| Missing/reordered/unknown/completed independent stage | `CWEXT1505` |
| Unknown/elevated trust / provider-only claim | `CWEXT1501` |
| Refused candidate / error diagnostics | `CWEXT1503` / `CWEXT1504` |
| Missing Binding lock, wrong native tool version, unauthorized provider proof, stale lock under accepted coordinator | **Not supplied by this preflight**; existing P02/P08/P06 stage tests and native-only qualification required, never claimed as EXT15 PASS |

## Merged adapter and OS/tool matrix

| Producer / adapter | Merged implementation | Linux automated EXT15 scope | Native E2E / independent evidence |
| --- | --- | --- | --- |
| CIRCT / Verilator EXT02 #54 | Signed scalar HWIR candidate to pinned CIRCT CLI, opt-in Verilator **lint** | Managed semantic/negative fixture assertions | Real CIRCT/Verilator binary invocation **NOT RUN** without trusted native host, explicit paths, hashes, versions; lint is not equivalence |
| Icarus / cocotb EXT03 #63 | Icarus raw vector observation, deterministic replay and negative transport tests; cocotb driver only | Managed mock transport comparison cases | Native Icarus/VVP **NOT RUN**; Verilator generated simulator + Python cocotb **not qualified/executed** |
| Yosys / SBY EXT05 #60 | Strict raw property-job construction and log interpretation | Managed synthetic runner `--unit` only | SBY Python nested native process isolation **not qualified**; no live formal proof |
| Studio publication EXT14 #58 | Immutable external candidate artifact projection | Managed negative/raw fixture assertions | Unverified reports remain unindexed; no accepted studio evidence |
| EXT15 candidate preflight and smoke | Exact source-claim semantics, digest and trust checks | Managed standalone assertions when CI runner executes | NO-GO for C#↔RTL and accepted artifact |
| Windows/macOS or FPGA/ASIC target providers | No EXT15 qualification | NOT RUN | NO-GO |

Host SDK from `global.json`: `11.0.100-rc.2.26504.105` (.NET 11/C# 15). SDK `latestPatch` is allowed for general repository tooling; **EXT15 workflow checks exact observed `dotnet --version`**. Existing scalar CIRCT release pin for its prior workflow: `firtool-1.160.0` SHA-256 `187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e`; that is **not an independently sampled EXT15 native tool** nor necessarily EXT02 `circt-opt` pin. Do not confuse binary identities. Verilator/Icarus/VVP/SBY/Yosys/solvers **not installed, runtime-hashed or qualified** in this author container.

## Execution record, reproducibility, CI policy

Working tree is a private GitHub repository; GitHub connector was used for exact main/branch/PR state. Author environment:

```text
git --version                  -> 2.47.3 (exit 0)
git ls-remote https://github.com/yuriyyak23/CircuitWeave.git HEAD
                               -> exit 128 (Could not resolve host: github.com)
dotnet --info                 -> exit 127 (command not found)
command -v firtool/verilator/yosys/sby
                               -> not installed; no native invocation
```

**Local `dotnet restore`, `dotnet build`, `dotnet test` and managed executable test run: NOT RUN.** No claim of compile success is made without a runner. These are executable assertion harnesses, not VSTest-discoverable `dotnet test` suites. Native EDA invocation is NOT RUN; no version/hash/exit code is fabricated.

Dedicated workflow `.github/workflows/ext-cw15-e2e.yml` uses `actions/setup-dotnet@v4`, checks exact SDK, and executes real `dotnet restore`, `dotnet build -c Release --no-restore` and `dotnet run -c Release --no-build --no-restore` for P02/P03/P04/P05/P06/P08/P13/P14, EXT02/EXT03/EXT05/EXT14 and EXT15. EXT05 explicitly requires `--unit`; no implicit native test selection. Its separate required release gate prints accurate `NOT RUN` native/status matrix and intentionally returns **42** until genuinely independent EDA acceptance exists. CI job **failure** is deliberately distinct from a managed test PASS, and a configured workflow is NOT evidence of execution.

Original PR #61 CI: [run 42910990246](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910990246) reported failure, but returned `steps: []`, `runner_id: 0`; logs returned 404 BlobNotFound. No managed command output was available. The actual new post-merge fix run outcome must be separately inspected and recorded; until then tests are **NOT OBSERVED**.

Reproduction from repository root on an approved .NET 11 host:

```bash
dotnet --info
dotnet restore tests/CircuitWeave.EXT15.EndToEnd/CircuitWeave.EXT15.EndToEnd.csproj
dotnet build tests/CircuitWeave.EXT15.EndToEnd/CircuitWeave.EXT15.EndToEnd.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.EXT15.EndToEnd/CircuitWeave.EXT15.EndToEnd.csproj -c Release --no-build --no-restore
dotnet run --project tests/CircuitWeave.EXT05.Sby/CircuitWeave.EXT05.Sby.csproj -c Release -- --unit
```

## Threat model, SPDX/NOTICE/SBOM

Untrusted: `HardwareCandidateResearchResult`, caller-supplied pin and trust, all report status strings, source origin claims, graph nodes, RTL source text, tool stdout/version and optional raw Formal/Studio sidecars. Exact SHA-256 and semantic admission are strictly **data-integrity checks**; a malicious actor controlling both bytes and expected digest can still change the behavior and obtain at most an unqualified candidate. Only P02/P06's independently captured immutable source→lock→HWIR→RTL→tool→target provenance and evidence gate may authorize accepted output.

New EXT15 code does not copy, install, execute or redistribute external native tools. No implicit PATH, network fetch, user workspace shell, nested script engine or project-open execution. Approved native invocations require separately pinned executable and dependency closure, OS/permissions/isolation, verified tool version output, exact output hashes, independent Golden oracle, property/assumption/witness review, SPDX/NOTICE/license compatibility and SBOM/redistribution review. Until those are available, **native stage is NOT RUN**, not PASS. Existing Studio atomic publishing is a cooperative filesystem mechanism, not a security sandbox or a C#↔RTL proof.

Official upstream: [CIRCT](https://circt.llvm.org/), [Verilator](https://github.com/verilator/verilator), [cocotb](https://github.com/cocotb/cocotb), [Yosys](https://github.com/YosysHQ/yosys), [SBY](https://github.com/YosysHQ/sby).

**Readiness**: Scoped candidate integrity and immutable blocked Studio snapshot are GO only after their own managed smoke runs succeed. Full third-party end-to-end proof and `accepted` publication remain **NO-GO**.

## New draft PR #69: observed CI, not inferred

- Pull request: https://github.com/yuriyyak23/CircuitWeave/pull/69; head at first audit run `723f30c7a312b60d8b75e94a4b1d903766ea5842`.
- [GitHub Actions EXT15 run 43018730545](https://github.com/yuriyyak23/CircuitWeave/actions/runs/43018730545): status `completed`, conclusion `failure`.
- Job `managed-safe-scope` (130516259773): `failure`, `runner_id=0`, **`steps=[]`**. No observed SDK setup, restore, build, executable assertions or command exit codes; therefore **NOT RUN / NOT VERIFIED**, not a C# compile failure and not PASS.
- Job `native-e2e-go-no-go` (130516284853): `failure`, `runner_id=0`, **`steps=[]`**. Its intended exit 42 **was not observed executing**. Native test commands remain **NOT RUN** independently of this reported workflow conclusion.
- No runner-level log or signed test artifact was returned. The repository's unrelated default workflows show similar zero-step failures on this head. Root cause **UNDETERMINED**; requires runner-level GitHub Actions configuration/availability investigation outside EXT15 write allowlist.
- Current GO/NO-GO: source-reviewed fix proposed, **managed PASS unavailable** and **full EXT15 E2E NO-GO**. This draft PR must not be represented as release qualification.
