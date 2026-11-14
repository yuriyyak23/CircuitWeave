# EXT16 — pinned module-local optimization **candidates**, not accepted RTL

Status: **SCOPED CANDIDATE ONLY / NO-GO for qualified hardware optimization.**
Base: CircuitWeave main at 4457b4f7222b3325154365e43ca30092d0bd51d3
(PR #48 and #49 merged). Strict file ownership: PassExecution/External,
tests/CircuitWeave.EXT16.Optimization, one dedicated workflow and this file.
.NET host: repository global.json 11.0.100-rc.2.26504.105; C# 15.

## What was implemented

The opt-in ExternalOptimizationCandidateExecutor creates one P09
ExecutableHardwareModulePass (fully parallel/read-own only) for each run.
P09's real DeterministicHardwarePassPlanner determines module order and its
executor supplies input clones, a wave barrier, timeout, and replay.
The EXT16 worker deliberately returns the **identical module**, with effects
ReadModule. CircuitWeave's CanonicalHwirSerializer hashes the original entire
HWIR design and the post-pass candidate design. P09 clears any old evidence.

Three fixed and intentionally modest **candidate-only** profiles are emitted;
the tool-specific source must already be provided by an independently
qualified producer, not automatically translated from HWIR:

| Tool logical kind | Only supported input | Fixed command profile | Version probe |
| --- | --- | --- | --- |
| CIRCT | one module of valid MLIR | circt-opt input.mlir --canonicalize --cse -o candidate.mlir | --version |
| Yosys | one trusted, closure-complete Verilog module | yosys -Q -T -s optimize.ys; generated script: read_verilog -sv, hierarchy -check -top [safe identifier], proc, opt, write_verilog -noattr | -V |
| Berkeley ABC | one trusted, closure-complete BLIF module | abc -c "read_blif input.blif; strash; dc2; write_blif candidate.blif" | -c version |

The Yosys script is generated from an allowlisted, non-shell template.
Any prospective include/readmem/macro/source-closure issue must be refused
by the separately qualified IExternalOptimizationSourceGate **before** execution.
No arbitrary arguments, environment, imported project scripts, PATH lookup,
autoexecution, tool downloading, nested flow orchestrator, local Verilog
optimizer, P&R or recursive hierarchy optimization is included.

Tool pins are caller supplied ExternalOptimizerPin: exact logical ID,
revision, executable SHA-256, **exact stdout of version probe SHA-256** and
target SHA-256. The registered PinnedProcessToolBridge additionally verifies
the executable's absolute canonical path, root-owned permissions, executable
hash, invocation limits and restricted environment; EXT16 checks the returned
binary identity even for custom bridges. No hardcoded unverified tool version
or guessed executable digest is accepted. Tool bytes/actual versions cannot be
pinned *in this repository* until an authorized installation exists.

### Materialization, identity, cache, and budgets

Every source is keyed by module identity and must carry the exact whole-design
CircuitWeave canonical digest and SHA-256 of the UTF-8 source. Input is limited
to 2 MiB, output to 8 MiB, tool diagnostic capture to 256 Ki characters.
Only **leaf modules** with unambiguous ASCII top names are eligible.
An explicit pre-existing, empty, canonical non-link **0700** work directory
is required on Linux. The version probe must preserve both 0700 permissions
and an empty workspace. The generated replay subdirectories are also 0700.
Stable filenames input.[v|mlir|blif], candidate.[v|mlir|blif], optimize.ys are
written in a digest-named, replay-indexed subdirectory; pre-existing directories,
symlink output, source mutation, rewritten Yosys scripts, invalid UTF-8,
embedded NULs and missing/oversized output cause refusal.
Replay compares full output text and SHA-256. Before any await, the entire HWIR
design is serialized and **deserialized twice** through CircuitWeave's own
canonical codec: one independent deep copy for the source gate, one frozen
input for P09. Caller changes during the version probe cannot silently change
the design being optimized. After the pass, the candidate HWIR canonical hash
must equal the frozen design with P09's documented evidence invalidation;
otherwise EXT16E009 refuses. This is identity protection, not equivalence.
P09 controls wave failure and
limits workers to one in this initial profile (P09 still replays each pass twice).
Process timeout is <= 5 minutes per invocation; P09 enforces a worker budget
as an additional cooperative upper bound. Absolute path, inherited environment
and total process isolation remain ToolBridge responsibilities.

Candidate cache keys are domain-separated length-prefixed SHA-256 values over
profile ID, tool ID/revision/executable hash/version-output hash, target SHA,
source-gate qualification digest, design canonical digest, module ID, top,
exact source digest, timeout/policy digest, exact generated argv and script
bytes, fixed LANG=C/LC_ALL=C/TZ=UTC/SOURCE_DATE_EPOCH=0 environment, and version
probe arguments. Cache read validates its payload hash, output budget, its
ByteIdentical/Unproven assessment, exit metadata and pins; corrupt/stale
entries refuse, changed executable pin, revision, target or source invalidate.
Candidates optionally preserve ToolBridge's redacted ToolAuditRecord digest
and actual exit code for audit only (never as equivalence evidence). A real version probe is still required on cache hit.
Candidate cache writes are staged until P09 completes successfully.

**Deliberate P09 cache boundary:** P09's qualified module-local HWIR codec is
not registered for production use. Its HardwarePassContentCache can only cache
HWIR module values, not side-channel EDA output. EXT16 therefore calls P09
with cache:null and maintains a separate, optional bounded **candidate**
memoization cache; no evidence or equivalence flows from either cache.
The in-memory store now limits **both** record count (default 128) and total
UTF-8 output bytes (default 32 MiB), with a per-candidate 8 MiB limit and
lexical deterministic eviction. The bound counts encoded output bytes, not
CLR object overhead or disk usage; an entry larger than the cap refuses
with EXT16E006 rather than silently admitting it.
Enabling P09 HWIR cache here would silently skip candidate materialization and
is an explicit integration blocker, not a hidden workaround.

### Netlist comparison and trust

The only built-in positive observation is **ByteIdentical** if SHA-256 of
original and candidate text matches; this is an identity observation for the
supplied artifact bytes, not proof of C#↔RTL or full design equivalence.
Changed output is always **Unproven**. An optional
IExternalNetlistRefutationOracle can independently *refute* changed output,
including cached candidates; a refutation fails closed (EXT16E007).
Non-refutation is NOT a positive proof, even if the tool exit code is 0.
Independent EQY/SBY/formal evidence, matched clocks/resets/assumptions,
negative seeded mutations, witness verification and source→RTL provenance
must be checked by the separate Verification authority before any trusted
promotion. The extension never supplies a Verified result or mutates accepted
HWIR. The fake fixture negative oracle is a test, **not production proof**.

## Verification coverage and exact commands

Dedicated tests are a .NET executable smoke suite with fake
IHardwareToolBridge (NO native EDA simulation). It covers:
CIRCT/Yosys/ABC fixed CLI profiles; P09 replay and no accepted HWIR mutation;
stable digest across independent runs; cold/warm cache; executable/revision/
target/source invalidation; wrong binary/version/source pins; unqualified top;
source-gate refusal and attempted mutation of detached gate input;
hierarchy rejection; missing output; mutated input; nondeterministic output;
changed candidate stays Unproven; independently refuted mutation (including
cache hits); forged cache assessment; corrupt cached output; clean environment,
byte-budgeted lexical eviction, world-readable workspace rejection, side effects
from the version probe, caller-owned HWIR mutation during the version probe,
modified generated Yosys scripts, nonzero exit, malformed UTF-8, oversize output
and nonempty workspace rejection.
A full EDA toolchain invocation and independent equivalence proof are **NOT RUN**.

Run on a permitted .NET 11 Linux executor:

    dotnet --info
    dotnet restore tests/CircuitWeave.EXT16.Optimization/CircuitWeave.EXT16.Optimization.csproj
    dotnet build tests/CircuitWeave.EXT16.Optimization/CircuitWeave.EXT16.Optimization.csproj -c Release --no-restore
    dotnet run --project tests/CircuitWeave.EXT16.Optimization/CircuitWeave.EXT16.Optimization.csproj -c Release --no-build
    dotnet run --project tests/CircuitWeave.P09.PassExecution/CircuitWeave.P09.PassExecution.csproj -c Release
    git diff --name-only origin/main...HEAD

Local authoring environment (2026-11-11): command -v dotnet, circt-opt,
yosys, abc returned nothing. GitHub DNS was unavailable to local git, and
no real EDA executable was downloaded or executed. Local build/run statuses:
**NOT RUN**. GitHub workflow ext-cw16-opt **intends** to run the above hosted .NET fixture
commands. First PR-head attempt [42910495102](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910495102)
at 0841361229d6a06c710d95027b4caba1f26aa21a failed with no allocated
runner (runner_name empty, steps=[]); other unrelated workflows on that same
head likewise failed before any step. Thus no .NET test commands executed in
that run; **CI BLOCKED / NOT RUN**, not a compilation failure or test PASS.
Later commits require an additional **head-specific** check before any PASS claim.
"dotnet test" is not used because the dedicated project is a self-checking
console test harness, not an xUnit/VSTest test assembly. The fake bridge yields
0 exit codes by construction, which are NOT native EDA exit codes.

## Support, OS, and prerequisites

| Host/tool | Candidate path | Proof/evidence | Current test status |
| --- | --- | --- | --- |
| Linux .NET 11 + pinned CIRCT | guarded MLIR, fixed canonicalize/cse | NO-GO | fake fixture only |
| Linux .NET 11 + pinned Yosys | guarded Verilog, no nested ABC | NO-GO | fake fixture only |
| Linux .NET 11 + pinned Berkeley ABC | guarded BLIF, fixed strash/dc2 | NO-GO | fake fixture only |
| Windows/macOS | fail closed due ToolBridge host policy | NO-GO | NOT RUN |
| Unpinned/unknown tool or raw opened project | REFUSED | NO-GO | negative fixtures |
| Recursive modules/blackbox IP, P&R, RTL promotion | REFUSED/unsupported | NO-GO | hierarchy fixture |

## Threat model, licensing, release gates

External tools and input files are **untrusted for semantic claims**, though
the execution bridge requires a trusted root-owned executable chain on Linux.
The existing bridge is **not a container/sandbox**: dynamic libraries, plugins,
runtime child processes, filesystem writes outside working directory, privileged
tampering, symlink/path TOCTOU, source-language directives and hidden build
dependencies require a stronger external isolation/qualification policy.
Never point this executor at an opened untrusted workspace. No arbitrary
filesystem shell, PATH resolution or implicit outbound downloading is offered.
Workers leave candidate scratch artifacts in the explicit private 0700 workspace;
caller must still protect it from privileged processes and clean it after
collecting results. The output size is verified **after** execution: EXT16
cannot prevent a hostile native tool from filling disk, altering ancestor
directories or spawning descendants. Enforced disk quotas and process isolation
remain a production blocker, not a feature of the new byte-bounded RAM cache. Replay can run EDA
twice and must not be assumed idempotent for an unsafe plugin.

SPDX/NOTICE/SBOM checkpoint: CircuitWeave repository contains GPL-3.0 license
text; this change vendors **no** CIRCT, Yosys, ABC binaries or bundled source.
Upstream licenses to audit before redistribution:
CIRCT/LLVM Apache-2.0 WITH LLVM-exception; Yosys ISC; ABC's University of
California permission-and-notice text (confirm the exact SPDX classification,
and transitive licenses). An installation-specific SBOM must include native
binary SHA-256, upstream commit/build flags, shared libraries, licenses,
NOTICE files, copied notices and third-party extensions. None was produced in
this tool-free environment; **packaging / redistribution is blocked**.

References:
- CIRCT https://github.com/llvm/circt and https://circt.llvm.org/docs/
- Yosys https://github.com/YosysHQ/yosys
- ABC https://github.com/berkeley-abc/abc/blob/master/copyright.txt
- Existing P09 docs docs/implementation/P09_Deterministic_Pass_Execution.md
- External gates docs/architecture/external-tools/INTEGRATION_GATES.md
- Independent evidence boundary src/CircuitWeave.Verification/External/RtlEquivalenceContracts.cs

## Open blockers

1. No qualified production source gate, native tool installation revision/hash,
   plugin/library/SBOM assessment or sandbox/permissions beyond ToolBridge.
2. P09 module-local canonical codec is not qualified for production; candidate
   cache cannot be promoted into P09 HWIR/evidence cache.
3. No independent equivalence results with a negative seeded hardware mutation,
   complete assumptions/clock/state relation or trusted evidence authority.
4. No real native EDA execution or before/after semantics proof, hence no PPA,
   netlist equivalence claim, source fidelity, or accepted optimized RTL.

## Post-merge audit and corrective PR (2026-11-11)

Audit base: `main` `dc638f025bcaf00ad0f2dfd5dfd0595ab6c0232a`;
original EXT16 PR #56 merged as `d06bc6a827f659d449b49ac90e3daf6e07fb7b72`.

Verified by source review:
1. **EXT16-F01 (high): mutable HWIR after await.** The original flow hashed
   caller-owned HWIR, then awaited ToolBridge version output before giving the
   same mutable design to P09. Caller edits during the await could decouple
   the digest from the design actually executed. The correction uses a full
   canonical serialize/deserialize snapshot before the await, a separate
   deep-cloned source-gate design, and a post-P09 canonical integrity check.
2. **EXT16-F02 (high): unbounded candidate cache RAM.** An entry-count cap
   of 100,000 with outputs up to 8 MiB was not a practical memory bound.
   The corrected in-process store adds a configurable total UTF-8 byte cap,
   per-record cap, and deterministic lexical eviction.
3. **EXT16-F03 (security): overly permissive scratch paths.** An empty,
   non-symlink directory could still be world-readable, exposing sensitive
   RTL input. The correction requires explicit `0700` and checks permissions
   again after version probe and candidate execution.
4. **EXT16-F04 (integrity): missing post-tool script validation.** Generated
   Yosys script was included in the cache key but a tool could rewrite it.
   The correction verifies script bytes after execution. Invalid UTF-8/NUL
   outputs and version-probe workspace side effects fail closed.

Dedicated negative fixtures were extended for F01–F04, wrong versions/pins,
nonzero exit, malformed outputs, and corruption. All native-tool commands,
formal proof and real mutation qualification remain **NOT RUN**.

### Execution evidence for this audit

- `command -v dotnet`, `command -v circt-opt`, `command -v yosys`,
  `command -v abc` in the authoring runtime: no executables found.
- `dotnet --info`: `bash: dotnet: command not found` (no exit-code PASS).
- Original PR #56 exact-head EXT16 run
  [42911783319](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42911783319):
  **FAILURE before runner steps** (`runner_name=""`, `steps=[]`).
- At audit start, current `main` CI (for example net11-scaffold at
  `dc638f...`) was also failure; no evidence of an EXT16 .NET pass was
  available. The new corrective PR's checks must be evaluated on its
  **actual head**; any pre-runner failure is a BLOCKED/NOT RUN result.
- No real native EDA binary checksum or revision is invented or packaged;
  no independent hardware equivalence authority is implemented.

The above changes are narrowly confined to this EXT16 executor, its dedicated
test fixture, and this document. The original E-C00–E-C08 qualification
gates and the external sources, pins, SPDX/NOTICE/SBOM, isolation and
equivalence blockers remain unchanged.
