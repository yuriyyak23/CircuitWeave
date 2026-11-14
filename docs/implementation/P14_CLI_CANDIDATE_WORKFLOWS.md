# P14 — pinned Golden AddWord candidate CLI (bounded v1)

## Scope and explicit hardware profile

- Original PR: #24, merged. Post-merge fix branch: fix/cw-p14-postmerge-validation, based on main 85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e.
- Written files: src/CircuitWeave.Cli/Program.cs, src/CircuitWeave.Cli/CandidateCliWorkflow.cs, tests/CircuitWeave.P14.Cli/**, .github/workflows/cw-p14-cli.yml and this P14 document. All other paths read-only.
- Commands: candidate addword, hwir inspect, hwir validate; no accepted RTL, no backend invocation, no simulator stub. Former manifest and Studio demo commands are retained.
- Input: the exact unchanged Git object at HybridCPU-v2 commit 6946ccab9d888f7dae0a4d8e18480f436138acd9, ScalarAluOps.cs blob c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc. Bounded AddWord/SignExtendWord projection only; **not** a full Golden assembly/CPU.
- Profile: hwbindings/v0.2 proposed hybridcpu.scalar.addword.v1, hwp-scalar-v1, combinational 64-bit result, wrap, latency 0 / II 1. Existing GoldenAddWordCandidateCompiler performs exact blob, selector, Roslyn closure/effect checks and scalar HWIR validation.
- Output: CLI-only cwcli.addword-candidate/v1 JSON with scalar typed nodes and real input/closure/HWIR digests; cwcli.stage-report/v1 JSON stdout and immutable report. P03 now includes a distinct general CanonicalHwirSerializer, but this versioned CLI interchange is not interchangeable with it or proof metadata. Source origin recorded in a re-imported candidate is a claim, **not** a fresh source-byte verification.

## Exit and diagnostic contract

- Exit 0: candidate artifact generated or bounded scalar HWIR checked; always status candidateOnly, not accepted.
- Exit 2: fail-closed JSON status refused, including HWG06xx and HWB01xx codes from the existing real compilers/codecs.
- HWC1400 unsupported request/RTL/formal; HWC1401 pinned candidate created; HWC1402 incorrect arguments; HWC1403 missing/unsafe filesystem; HWC1404 size limit; HWC1405 unproposed/missing selector; HWC1406 malformed/unsupported artifact; HWC1407 recomputed HWIR digest mismatch; HWC1408 bounded semantic/admission replay failure; HWC1410 scalar revalidation, not independent evidence; HWC1411 stale source/symbol pin or raw Golden SHA-256 mismatch; HWC1412 invalid AddWord-specific semantics despite valid scalar digest.
- Successful stages: goldenBlobIdentity, manifestAdmission, roslynProjection, ownedClosure, scalarHwirValidation = Passed. rtlEmission, formalVerification, independentVerification, acceptedBinding = NotRun. Re-import operations explicitly mark sourceRecompilation = NotRun.
- Negative reports never promote a stage and always show candidateExecution = Refused, later evidence stages = NotRun.

## Requirement → method → smoke evidence → acceptance gate

| Requirement | Implementation method | Positive / negative / mutation | Gate |
|---|---|---|---|
| Truthful routing/help | Program.Main; CandidateCliWorkflow.RunAsync/Unsupported | help contains candidate and NotRun; rtl emit / hwir emit refused | no unsupported command returns success |
| Exact CLI options | ParseOptions | 3 required options; repeated/unknown refused HWC1402 | no ambiguous selector |
| Bounded source and strict manifest | ReadLimited; HardwareManifestCodec.Parse; AddWordAsync | exact SHA-1 + SHA-256 blob succeeds, valid explicit source/symbol pins admitted; stale optional pins HWC1411; source byte mutation HWG0601; malformed HWB0100; blocked HWC1405 | real compiler must run; only proposed AddWord |
| Roslyn closure and HWIR digest | GoldenAddWordCandidateCompiler.Compile; AddWordAsync | original source/closure/symbol/HWIR SHA-256, internal scalar replay | candidateOnly despite success |
| CLI artifact interchange | Encode; Bytes; Digest | 1 top scalar module, exact AddWord six-op chain/ports/driver; valid-but-different semantic ID or add→sub mutation with recomputed digest HWC1412; inconsistent discriminated nodes HWC1406 | no general HWIR serializer or RTL output |
| Inspect and validate | InspectOrValidate; RejectDuplicateProperties; ScalarCombinationalHardwareIrValidator.Validate | inspect and validate replay digest; wrong digest HWC1407; unknown opcode HWI0205; malformed HWC1406 | only bounded scalar validation; source recompile NotRun |
| Filesystem confinement | Workspace; ReadLimited; PublishAsync | absent root HWC1403; immutable replay; source/HWIR size limits HWC1404; linked source/root refused; lock collision refused; fixed basenames | existing absolute workspace, no linked ancestors, atomic file rename |
| Stable reports | SuccessStages; Refused | deterministic replay produces identical JSON and two immutable files; refusal reports NotRun | no fake equivalence/acceptance |
| Tests and CI | tests/CircuitWeave.P14.Cli/Program.cs; cw-p14-cli.yml | pinned source positive, negatives, mutation, repeat, allowlist | green dedicated CI needed for GO |

## Reproduction (from repository root)

The only source fixture is copied under the P14 test allowlist, byte-for-byte from the pinned original Git blob. It is read-only test data.

~~~bash
dotnet --info
git rev-parse HEAD
dotnet restore tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj
dotnet build tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj -c Release --no-build
workspace="$(mktemp -d)"
dotnet run --project src/CircuitWeave.Cli -c Release -- \
  candidate addword \
  --golden-source "$PWD/tests/CircuitWeave.P14.Cli/fixtures/ScalarAluOps.golden.txt" \
  --manifest "$PWD/tests/CircuitWeave.P14.Cli/fixtures/bindings.v0.2.json" \
  --output "$workspace"
candidate="$(find "$workspace" -maxdepth 1 -name 'candidate-*.json' -print -quit)"
dotnet run --project src/CircuitWeave.Cli -c Release -- hwir inspect "$candidate"
dotnet run --project src/CircuitWeave.Cli -c Release -- hwir validate "$candidate"
git diff --name-only origin/main...HEAD
~~~

## Run log, limits and deferred integration

- Verified by GitHub connection on 2026-11-10: main SHA 4119439cbab0836d0452a81becd530c663b81887; no open PR on initial inspection; Golden source fixture returned exact expected Git blob SHA-1.
- Local git clone/fetch, restore, build, test, and actual tool execution: **NOT RUN** in author environment (git remote host DNS unavailable; dotnet CLI not installed). GitHub API branch/files are the delivery mechanism. CI outcome and exact head SHA must be captured from the PR after workflow runs; no green assertion without logs.
- Full solution build, CIRCT/Icarus/Verilator, formal, independent verification, RTL and full Golden CPU: **NOT RUN**.
- Nonzero simulated tool failure: **NOT RUN** (no simulator/mock is launched). Explicit unsupported rtl emit --simulate-tool-exit 1 returns HWC1400 instead; no fake tool status.
- Workspace file writes are atomic per file via temp + rename and immutable name; they are not one multi-file transaction. Adversarial concurrent path replacement across filesystem checks is not proven secure without a future handle-based adapter. No claims of TOCTOU elimination.
- INT-03 still needs qualified generic frontend↔HWIR interoperability (P03 serializer exists but P14 interchange is separate); INT-04 and INT-05 remain mandatory before accepted RTL/formal gate. No cross-pool files edited.

**Go/No-Go**: GO only for **pinned AddWord → bounded candidate CLI**, subject to a green new follow-up CI run. NO-GO for accepted RTL, Golden CPU-wide compilation, independent equivalence and proof. Do not merge automatically.

 
## Post-merge review of original PR #24 (2026-11-10)

The following defects were identified against fresh merged main \`85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e\`:

1. **HWC1411 optional identity pins.** A valid strict v0.2 manifest may declare sourceDigest/symbolDigest. GoldenAddWordCandidateCompiler recalculates projection identities, but the original CLI never compared an optional declared value to the computed value; stale pins could pass. CLI now compares both after real compilation and refuses before file publication. Additional fixed Golden raw source SHA-256, independently anchored to the fixture: \`f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe\`.
2. **HWC1412 weak AddWord-specific import.** General scalar validator and recomputed canonical scalar digest only establish that a graph is in the scalar subset, not that it implements *this* pinned AddWord. The former import allowed another legal scalar operation (e.g. sub) with a correctly recomputed hash under the AddWord candidate schema. Enforce exact module semantic ID, port types/directions, six-op add→signed-extension wiring and output driver after generic admission.
3. **HWC1406 ignored variant fields.** Original node decoder dropped fields unrelated to discriminated node kind (e.g., an op with an output port also set). Reject incompatible fields and missing/mismatched primary origins rather than silently dropping data.
4. Added mutation tests that recompute *valid* scalar digests after deliberate semantic alterations; explicit correct and stale identity pins; wrong raw source SHA-256 envelope; linked input/root; byte limits; lock collision. This distinguishes structural scalar acceptance from actual AddWord identity.

**Boundaries:** Re-import still does not recompile Golden source or establish trusted provenance; sourceRecompilation, RTL emission, formal and independent acceptance remain NotRun. Per-file atomic publication does not prove handle-based TOCTOU security.

### Validation follow-up
- GitHub: merged #24 and base main inspected directly.
- Local toolchain/clone: NOT RUN (dotnet unavailable; GitHub remote DNS unavailable).
- Follow-up CI: PENDING at edit time. Actual run, compiler errors/fixes, SHA and full result are recorded in the follow-up PR body.
- Original #24 P14 CI #42749134235/#42749140563: GREEN only for old code.
- CIRCT, RTL, formal, full HybridCPU: NOT RUN / NO-GO.
