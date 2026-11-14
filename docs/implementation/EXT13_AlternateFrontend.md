# EXT13 — alternate frontend ecosystems, ROHD offline candidate slice

Status: **fixture-gated data-only PoC, NOT a working ROHD producer or an EDA-qualified foreign frontend**. Reviewed against
CircuitWeave `main` `4457b4f7222b3325154365e43ca30092d0bd51d3` (original base); re-audit at `dc638f025bcaf00ad0f2dfd5dfd0595ab6c0232a` (2026-11-11),
after merged PR [#48](https://github.com/yuriyyak23/CircuitWeave/pull/48)
and [#49](https://github.com/yuriyyak23/CircuitWeave/pull/49). The contract
`External/AlternateFrontendContracts.cs` remains unchanged. Dependency is the
[external tools roadmap](../roadmap/circuitweave/09_External_Tool_Adoption_2026-11-10.md),
[G0–G8](../roadmap/circuitweave/08_Audit_Implementation_Gates.md), and existing provider scaffold.

## Upstream discovery — not four installed integrations

| Framework | Observed public API / actual flow | Public license information | Decision |
|---|---|---|---|
| [SharpHDL](https://gitlab.com/SharpHDL/SharpHDL), [NuGet profile](https://www.nuget.org/profiles/araiguma) | .NET/C# DSL; `SharpHdl.Core` module/AST, `SharpHdl.Emit` Verilog, `SharpHdl.Sim` cycle simulator. NuGet 0.3.8 (2026-09-18) targets .NET 10. | Exact license and transitive redistribution obligations **not independently obtained** from accessible upstream text. | **BLOCKED**, do not load package or assume MIT. |
| [SME](https://github.com/kenkendk/sme) | .NET C# processes/message buses; simulation trace -> VHDL generator + generated testbench from supported C# subset. Distinct scheduling/latency contracts. | Repository advertises **MIT**; dependency license closure unreviewed. | Research only, no VHDL or process importer. |
| [Quokka.FPGA](https://www.nuget.org/packages/Quokka.FPGA/), [Quokka.RTL](https://www.nuget.org/packages/Quokka.RTL) | NuGet Quokka.FPGA 0.1.8.232 (.NET Standard 2.0) converts supported C# to VHDL/Verilog; depends on Quokka.RTL and Roslyn. Quokka.RTL 0.1.8.590 also available. These are *different packages* and versions. | NuGet advertises **MIT** for both; dependency license closure and toolchain compatibility unreviewed. | Research only; no package added. Not the unrelated Quokka programming language. |
| [ROHD](https://github.com/intel/rohd), [API docs](https://intel.github.io/rohd-website/docs/modules/), [package](https://pub.dev/packages/rohd) | Dart `Module`, `addInput`, `addOutput`, `<=`, `build()`, `dumpSystemVerilog()`; **0.7.0 removes** `Module.generateSynth()` and requires Dart SDK `^3.6.0`. Exports candidate SystemVerilog. Built-in event simulator supports 0/1/X/Z. | **BSD-3-Clause**, Intel copyright and attribution/non-endorsement conditions; [license](https://pub.dev/packages/rohd/license). | **Chosen:** exact pinned, *offline* HDL candidate intake, not producer execution. |

Research is based on published APIs/descriptions; no upstream framework was installed
or compiled, and no transitive package SBOM was audited. API shape or a permissive
SPDX tag is **not** a source-to-RTL equivalence guarantee.

### Selected route and exact pins

The only implemented production class is
`RohdOfflineCandidateFrontend : IAlternateHardwareFrontend`, in
`src/CircuitWeave.Frontend.Roslyn/External/Ecosystems/`. It accepts **caller-supplied
in-memory bytes** for Dart source, candidate SystemVerilog, source-map wrapper JSON,
diagnostics wrapper JSON, and license notice; separately injected **trusted SHA-256
pins** must match every byte sequence. It also checks exact source descriptor,
profile, upstream revision, package version, SPDX string, a strict data-only
1-bit AND shape, an **anchored fixture-only text gate** for SystemVerilog
and a closed JSON schema for sidecars. The HDL gate accepts only the exact
one-module AND2 syntax `module And2(input logic a, input logic b, output logic y);
assign y = a & b; endmodule` (ASCII whitespace may vary). This gate is
**not a general SystemVerilog parser, ROHD output compatibility guarantee,
lint, simulation or equivalence proof**. Native ROHD output has not been
generated; unknown real output remains blocked. The code never opens
paths, network connections, subprocesses or DLLs.

| Item | Exact pin / policy | What is actually verified |
|---|---|---|
| ROHD release profile | Git tag `v0.7.0`; tagged `pubspec.yaml` declares `version: 0.7.0`, Dart SDK `^3.6.0` | Metadata only; pub archive and SDK were not resolved |
| ROHD Git release tag | [`v0.7.0`](https://github.com/intel/rohd/tree/v0.7.0) -> Git commit `01b2a7e3afee940fab91e0d6537f7d5ef75a90a5` | Exact revision in lock, tag fetched; no signed release-chain verification |
| License | `BSD-3-Clause`, separate notice bytes SHA-256 | Byte identity and SPDX metadata, **not** legal approval or license provenance |
| Source closure | caller's `SourceSetDigest` and independently supplied source pin | SHA-256 of supplied source bytes only; dependency closure not reconstructed |
| HDL, origin map, diagnostics, notice | distinct lower-case 64-hex SHA-256 in trusted lock | Actual in-memory bytes versus lock |
| Declared Dart language profile | `Dart/3.6.0` (`AlternateHardwareSource.LanguageVersion`) | Literal claim, **not** a pinned executable |
| Producer `dart`, ROHD dependencies, native EDA | **NO executable/version/hash pin available in this environment** | Execution **DISABLED**, not implicitly resolved from PATH |
| Host compiler | repository `global.json` 11.0.100-rc.2.26504.105 / C# 15 | Build is delegated to explicitly configured CI; local SDK absent |

The lock must originate in an **independent trusted approval step**, not a manifest
supplied by a user or the Dart generator itself. The class does not authenticate
the authority of that lock. The strict fixture gate now refuses self-repinned
HDL whose text differs from the one admitted AND2 spelling. A self-repinned
**malicious Dart source** paired with unchanged fixture HDL can still produce
an unqualified candidate, as explicitly demonstrated by a negative test.
This is intentionally **not** a binary pin for a producer that was never run.

### Candidate-only boundary

```
untrusted Dart source + untrusted pre-exported SV + wrapper sidecars
      + independently supplied SHA-256 pins / exact ROHD release metadata
  -> bounded digests + fixture-only HDL syntax check + profile + sidecar preflight
  -> AlternateHardwareHdlCandidate(format, HDL digest, map digest, diagnostic digest)
  -> existing independent ToolBridge/RTL lint/simulator/comparator/evidence ladder
  -> possible independently accepted evidence (NOT implemented here)
```

`CopyUntrustedSystemVerilog()` explicitly returns raw bytes and must never be
used as authority. **No** Roslyn admission, Hardware Bindings, canonical HWIR,
HwComponent, source provenance resolution, IP lock, ToolBridge runner,
verification ladder, Studio viewer or LSP diagnostics were modified. No foreign
AST may become trusted HWIR. Even a successful external compiler, Verilator
exit code 0 or independently linted syntax is insufficient for Golden
equivalence.

Sidecars use *EXT13 wrapper schemas*, not a claim that ROHD natively emits
this source map or diagnostics format:

- `cw-ext13-origin-map/v1`: exact `And2.dart` / `And2.sv` names, linked source
  and HDL digests, one positive line-to-line entry bounded by each text file's real line count. Mapping remains
  **submission-asserted**, not verified source provenance.
- `cw-ext13-diagnostics/v1`: strict object with empty `messages` only.
  Nonempty/error diagnostics are a refusal pending reviewed mapping policy.
- Source map lines are not proven to correspond to AST nodes/RTL terms.
  There is no authority transfer from this metadata.

## Semantic ABI compatibility / refusal matrix

Only the named fixed PoC fixture shape is a candidate. These checks validate declared
shape, pinned bytes, a strict textual AND2 spelling, and in-range map lines;
they do **not** independently parse arbitrary HDL or simulate hardware.
Any genuine ROHD output outside the fixture grammar is **BLOCKED**.

| Dimension | EXT13 accepted claim | Rejected / proof requirement |
|---|---|---|
| Ports / types | `a,b -> y`: 1-bit scalar logic, named ports | any non-1-bit ports, structs, enums, interfaces, inferred generics |
| Packed | scalar width 1; no dimensions | vectors / packed arrays pending bit ordering and signedness proof |
| Unpacked | rank 0 | arrays, memories, dynamic widths, multi-dimensional layouts |
| Clock / domain | purely combinational; no clock | FFs, latches, asynchronous domains, CDC |
| Reset | none | active level, sync/async, reset dominance not qualified |
| Unsigned | unsigned bitwise AND | signed arithmetic, extensions, shifts, overflow, truncation |
| X / Z | 2-state assumption only | 4-state observability, unknown initialization, tri-state, casex/casez |
| Temporal | zero-cycle pure combinational dependency | delta-cycle ordering, ready/valid, latency, edge timing, races |
| Operation / RTL bytes | strict `assign y=a&b;` fixture syntax (ASCII whitespace changes only) | even self-repinned OR, FF, X/Z, packed/unpacked, macros, comments or extra modules must refuse; real ROHD layouts unknown |
| Source/runtime | exact ROHD 0.7.0, pinned revision and hash-checked submission | other ecosystems, unspecified exporter, unpinned source/binaries |
| License | reviewed `BSD-3-Clause` metadata and pinned notice | differing/unknown license; no automatic commercial redistribution |
| HDL form | candidate bytes labelled SystemVerilog | no HDL grammar parser or semantic certification; actual lint+compare **BLOCKED** |

Refusal codes: `CW13-001` invalid/oversized inputs; `002` mismatched
digest; `003` unknown source/language/profile/top; `004` license;
`005` type/clock/reset/XZ/temporal shape; `006` map; `007`
diagnostics; `008` upstream version/revision; `009` invalid UTF-8, embedded NUL,
or syntax outside the strict AND2 fixture. Cancellation propagates.
Submission size caps: source 256 KiB, SV 512 KiB, each sidecar 128 KiB,
notice 16 KiB. Source/HDL must be strict UTF-8; source-map lines must be within
actual text line counts. Byte arrays are copied on intake and on export.

## Two-input test / currently blocked real vertical slice

`tests/CircuitWeave.EXT13.Alternate/Program.cs` contains a **handwritten
illustrative** ROHD `And2` source and a **handwritten illustrative**
SystemVerilog `assign y = a & b;`. The smoke test verifies stable
candidate and source-map/diagnostic hashes, defensive copies, source/top/profile
mismatches, modified HDL bytes, license/version refusals, semantic-profile
mutations, malformed/duplicate-key JSON, oversized input, cancellation and
a self-repinned changed `a | b` HDL that the strict fixture gate now **refuses**.
Its four AND truth-table combinations and OR mutation are **synthetic
calculations**. No real generated HDL or simulator outputs are asserted.

Required before qualifying a live ROHD exporter:
1. Pin Dart SDK `dart` executable SHA-256, ROHD tarball/package archive
   SHA-256, transitive pub dependency closure, exact invocation and isolation;
   ROHD 0.7.0 Git commit alone is not enough.
2. Produce `And2.sv` by **real** `await myModule.build();
   myModule.dumpSystemVerilog()` from ROHD 0.7.0, capture exact raw bytes, source closure, diagnostics and
   wrapper map; pin all output SHA-256 in an independently approved lock.
3. Route real lint/elaboration and four combinational vectors through existing
   **independent pinned ToolBridge** providers, compare independently
   observed RTL `y` against AND oracle; mutate `&` -> `|` and require a
   mismatch, not a good tool exit status. Preserve exact command args, tool
   digests, inputs, exit, stderr/truncation and evidence scope.
4. Reject unknown or inconsistent X/Z semantics, cycle/delta mismatches,
   unsigned width errors, sidecar spoofing, timeout or missing tool; obtain
   explicit license/NOTICE/commercial redistribution review. Without those,
   the integration stays **NO-GO**.

### GitHub CI pre-step infrastructure failure (PR #52)

The [first EXT13 run](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910307872)
was **failure** at 2026-11-10 21:59:37 UTC, but GitHub reports
`runner_id=0`, empty `runner_name`, `steps=[]`, and the log download
returns `404 BlobNotFound`. The other triggered repository workflows also
failed before any available job steps in the same window. This is **not
a compilation failure and not a test PASS**; the cause (runner
allocation/account/billing/infrastructure) remains unconfirmed.
The follow-up [run 42910584952](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910584952) on commit `c0c04f3a9374d3776c2c58905953c11a4e6ac2b7` likewise reports `failure` with an empty step collection; no build diagnostics are available. The own restore/build/smoke commands were **NOT RUN**. Do not label this
red workflow as a code test or claim its root cause without usable logs.

### Exact command / status record

| Command / check | Current environment (2026-11-11) | Result |
|---|---|---|
| `command -v dotnet` | no executable | NOT INSTALLED, exit=1 |
| `dotnet --info` | shell: command not found | NOT RUN, command lookup exit=127 |
| `command -v dart` / `iverilog` / `verilator` / `yosys` | no executable | NOT INSTALLED, each lookup exit=1 |
| `dotnet restore tests/CircuitWeave.EXT13.Alternate/CircuitWeave.EXT13.Alternate.csproj` | cannot execute | NOT RUN |
| `dotnet build tests/CircuitWeave.EXT13.Alternate/CircuitWeave.EXT13.Alternate.csproj -c Release --no-restore` | cannot execute | NOT RUN |
| `dotnet run --project tests/CircuitWeave.EXT13.Alternate/CircuitWeave.EXT13.Alternate.csproj -c Release --no-build` | cannot execute | NOT RUN |
| `dotnet test` | executable smoke suite, **not** VSTest/xUnit | NOT RUN; `dotnet run` is the actual test command |
| actual Dart -> SV, EDA lint, independent RTL simulation/compare | no pinned tools or approved bridge invocation | **NOT RUN / BLOCKED** |

CI `.github/workflows/ext-cw13-ecosystems.yml` is configured to run an isolated .NET 11
restore/build/smoke+repeat using the repo SDK pin and OWN allowlist. It does
**not** install Dart/ROHD or run unpinned EDA tools. GitHub Actions logs
must be consulted for any future PASS claim; workflow configuration alone
does not prove success.

### OS/tool capabilities and permissions

| Host | .NET 11 byte-only candidate | Dart/ROHD emitter | EDA verification |
|---|---|---|---|
| Linux CI | configured, previous runs failed before runner steps; NOT RUN | not installed / NOT RUN | unqualified binaries / NOT RUN |
| Windows | code intended portable; untested | no pinned SDK / NOT RUN | ToolBridge security policy is Linux-specific; BLOCKED |
| macOS | untested | no pinned SDK / NOT RUN | no approved runner / BLOCKED |

Threats: malicious foreign source can execute arbitrary code in Dart;
packages can fetch dependencies, execute build hooks or rewrite outputs;
hostile source maps/diagnostics can spoof source attribution; a tool path
may be replaced after hashing; success outputs can be stale or semantically
wrong; a self-authored lock can simply bless the wrong RTL. Countermeasures
in **this** scope: no tool execution, network, PATH, workspace shell,
filesystem reads or untrusted plugins; bounded copied bytes, exact digests,
schema checks, conservative semantic profile, candidate-only result.
External tool execution still requires reviewed trust boundary/isolation
and the existing ToolBridge, and **cannot** be introduced here as a
parallel process runner.

### SPDX / NOTICE / SBOM record

- CircuitWeave changes authored here: `SPDX-License-Identifier: GPL-3.0-only` source
  headers, consistent with the root repository GPLv3 license; no third-party HDL library, generated Dart output, NuGet or Dart
  packages copied or referenced as runtime dependencies.
- Selected prospective component: GitHub ROHD `v0.7.0` tag; prospective pub package coordinates `pkg:pub/rohd@0.7.0` are **not an installed or verified pub archive**. Upstream Git
  `01b2a7e3afee940fab91e0d6537f7d5ef75a90a5`, SPDX
  `BSD-3-Clause`; copyright Intel 2021–2026. Source/binary
  redistribution requires retaining copyright, license and disclaimers;
  no endorsement. Actual package archive SHA-256, full SBOM and NOTICE
  bundle remain **UNRESOLVED**.
- Developer-supplied notice sidecar is pinned but **not** treated as
  confirmation of legal rights. No commercial redistribution approval is
  inferred from the metadata. SharpHDL/SME/Quokka are not installed or
  bundled.

## Post-merge audit corrections (2026-11-11)

Merged PR [#52](https://github.com/yuriyyak23/CircuitWeave/pull/52)
had commit `d09e74ef013e5af41628951ff7f662295788cfdc`.
Re-audit based on latest main `dc638f025bcaf00ad0f2dfd5dfd0595ab6c0232a`.

**Defects and fixes:**
1. Reproduction instructions used `Module.generateSynth()`, removed by
   ROHD 0.7.0. Use `await myModule.build(); myModule.dumpSystemVerilog()`,
   and explicitly `super(name: 'And2')` in the illustrative Dart class.
   Upstream [tagged changelog](https://github.com/intel/rohd/blob/v0.7.0/CHANGELOG.md),
   [tagged API implementation](https://github.com/intel/rohd/blob/v0.7.0/lib/src/module.dart)
   and [pubspec](https://github.com/intel/rohd/blob/v0.7.0/pubspec.yaml).
2. The original `RohdAnd2Shape` was **only a caller-provided assertion**.
   Self-repinned OR, FF, X/Z, preprocessor or extra modules could be mislabeled
   as an AND2 candidate. The follow-up applies an **anchored,
   exact-one-fixture lexical gate** before returning a candidate and tests
   repinned mutants. It is NOT an independent proof or universal SV parser.
3. The source-map wrapper previously accepted out-of-range line numbers.
   Now both line positions must fall within the actual decoded source/HDL.
4. Source language previously said only `"Dart"`; the declared profile now
   uses `"Dart/3.6.0"` (satisfies ROHD v0.7.0 tagged pubspec minimum).
   This does NOT pin or attest a Dart SDK executable.

**Still blocked:** Even the tightened lexical gate is a synthetic fixture
preflight, **not a working ROHD exporter**. It can reject legitimate ROHD output
until an actual producer's text is captured, pinned, reviewed and independently
tested. A self-repinned, non-equivalent *Dart source* paired with the
fixture HDL still yields only a candidate, as an intentional no-trust test.
Bounded map positions do not authenticate line attribution.
The full ROHD/pub dependency archive SHA-256, SDK/EDA binary pins,
real Dart execution and RTL independent differential evidence are missing.

**Audit-host checks:** `command -v dotnet`, `dart`, `verilator`,
`iverilog`, `yosys` each returned exit **1**; `dotnet --info` command
lookup returned **127**. The standalone Python SHA-256 calculation of the
illustrative SystemVerilog text confirmed the existing fixture digest
`f22da1ca1318755cdb5832d9c74859d7ee405fc4b78f04bd625e04a609ebd0a5`.
**C# build/test, Dart export, EDA lint/simulation and equivalence NOT RUN**.
A separate local Python `re` analogue (not compiled C#, not a code-coverage
claim) evaluated the same anchored AND2 pattern against 2 allowed string
forms, 10 maliciously modified forms, and the fixed SHA-256; it returned
`PASS` (exit 0). This supports fixture reasoning only and is not a
substitute for .NET 11 CI.
The EXT13 workflow's `actions/checkout` and `actions/setup-dotnet`
are now pinned to the verified upstream v4.3.1 commits
`34e114876b0b11c390a56381ad16ebd13914f8d5` and
`67a3573c9a986a3f9c594539f4ab511d57bb3ce9`.
These are workflow action pins, **not** native Dart/EDA binary pins.
Merged PR's GitHub jobs were infrastructure failures with zero steps; follow-up
CI must independently complete before any PASS statement.

**Gate result:** read-only pinned-candidate PoC implementation is ready for
independent SDK CI review. **G4/G5 and real third-party RTL equivalence are
NOT satisfied; production foreign frontend integration is blocked.**
