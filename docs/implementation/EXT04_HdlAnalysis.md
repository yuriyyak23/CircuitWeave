# EXT04 — pinned HDL semantic diagnostics and advisory quality

Status: **scoped adapter implementation; native integration BLOCKED pending externally approved pins and real compatibility runs**. The host implementation is .NET 11 / C# 15. No AST import, SystemVerilog-to-HWIR conversion, RTL acceptance, formal proof, equivalence assertion or Studio UI functionality is introduced.

## Base and immutable ownership

- Repository: `yuriyyak23/CircuitWeave` only. Base `main` at merge commit `4457b4f7222b3325154365e43ca30092d0bd51d3` (PR #48 and #49 merged).
- Anchors: `docs/roadmap/circuitweave/09_External_Tool_Adoption_2026-11-10.md`, `docs/architecture/external-tools/PROVIDER_OWNERSHIP.md`, the original two External contracts and the existing `IHardwareToolBridge` / `PinnedProcessToolBridge`.
- All additions are confined to `External/HdlSemanticAnalysisContracts.cs`, `External/HdlQualityContracts.cs`, `External/Slang/**`, `External/Verible/**`, `tests/CircuitWeave.EXT04.HdlAnalysis/**`, `.github/workflows/ext-cw04-hdl.yml` and this document.
- Preserved positional DTO constructors and interfaces; additive pinned-state/observational properties only. The existing Roslyn admission, Hardware Bindings, canonical HWIR, HwComponent, ToolBridge, IP qualifications, independent verifier and publication authority are untouched.

## Supported scope, exact trust boundary

**Source identity:** the calling host must explicitly prepare and authorize a trusted, canonical, absolute, non-symlink snapshot root. All primary SV files and every literal included file are supplied as a complete ordered, UTF-8 source closure with per-file lower-case SHA-256 and the computed `cw-ext04-source-set/v1` manifest digest. Slang input is an ordered translation unit with fixed top, ordered include roots, exact defines. No file-list auto discovery, PATH lookup, package resolution, relative CWD source dependencies or network access. All files are re-hashed before and after tool invocation. Bounded inputs: 128 files, 16 include roots, 64 defines, 8 MiB/file, 32 MiB aggregate, literal quoted single-line `\`include` in declared roots only, include-depth cap 16, hierarchy-depth cap 32 and generate steps cap 10000. Virtual `\`line` remapping, macro-computed includes, parent traversal, unpinned includes, bad UTF-8, missing files or stale hashes are refused. These checks are intentionally narrower than general SystemVerilog preprocessing. They are a conservative admission policy, **not** proof that arbitrary language-time filesystem effects cannot occur. Host must protect snapshot from unauthorized writes; the existing Linux bridge is not a sandbox or an atomic execute-by-descriptor facility.

**Tool permission:** constructors take `IHardwareToolBridge`, exact `HdlToolPin(ToolId, ExecutableSha256, ExactVersionStdout)` and `explicitlyApproved`. No native process launches if approval is false. All invocations go through the already owned ToolBridge. It enforces registered absolute native binary SHA-256 and Linux root-owned trusted executable policy. Version probing through the same bridge with `--version` must match exact pinned stdout, and result `ExecutableSha256` must match the requested pin. No independent executor or registry, no shell, implicit PATH, installer, remote fetch or arbitrary environment.

**Diagnostics:** slang JSON diagnostic array is parsed strictly, maximum 262144 captured characters, maximum 128 diagnostic records. Reported locations normalize to a relative path already present in the pinned closure, with 1-based line and byte-column checked against source bytes. Hash identity is attached to each diagnostic. Unknown output shapes, ambiguous location, foreign file, malformed JSON, contradictory exit/status, overflow, cancellation or version mismatch block or refuse. Exit code 0 is only an analyzer observation. `Completed` is **not** qualification, acceptance or Golden equivalence. `ExternalAstDigest` remains null; AST/SV semantics do not become portable HWIR.

**Verible:** lint is per original .sv/.v file, not multi-file elaboration; diagnostics use known `path:line:column: message [rule]` protocol. Formatter is only offered on lint-clean admitted files. It is invoked with `--failsafe_success=false`, never with `--inplace` or autofix. The resulting proposed text, original hash and proposal hash live in `HdlFormatCandidate` memory only. `ProposedOutputFiles` contains `memory:` URIs, **no source file is replaced**, and the adapter has no method that can apply formatted bytes. A future application requires a distinct, explicitly user-approved atomic writer owned outside this package, with stale-source recheck.

## CLI/protocol compatibility and why exact version is an approval gate

The chosen slang CLI protocol is the official [slang command-line reference](https://sv-lang.com/command-line-ref.html) plus [JSON diagnostic writer](https://github.com/MikePopoloski/slang/blob/master/source/diagnostics/JsonDiagnosticClient.cpp) and [CLI driver](https://github.com/MikePopoloski/slang/blob/master/source/driver/Driver.cpp). The adapter uses:

```text
slang --version
slang --quiet --std 1800-2017 --single-unit --disable-local-includes --max-include-depth 16 --max-hierarchy-depth 32 --max-generate-steps 10000 --error-limit 64 --diag-abs-paths --diag-column-unit byte --diag-json - --top <pinned-top> -I <absolute-approved-include-root> -D <exact-define=value> <ordered-absolute-primary-sources...>
```

The expected JSON is an **array** of entries with `severity`, `message`, `code` and optional `location` (a `FILE:LINE:COL` string). Nested notes/ranges are not imported; they are neither proof nor source-trust upgrades. The adapter deliberately does not request a slang AST dump.

The chosen Verible CLI is grounded in upstream [lint usage](https://github.com/chipsalliance/verible/tree/master/verible/verilog/tools/lint) and [formatter usage](https://github.com/chipsalliance/verible/blob/master/verible/verilog/tools/formatter/README.md):

```text
verible-verilog-lint --version
verible-verilog-lint --ruleset=<none|default|all> --rules_config_search=false --autofix=no --check_syntax=true --lint_fatal=true --parse_fatal=true --show_diagnostic_context=false <absolute-primary-file>
verible-verilog-format --version
verible-verilog-format --failsafe_success=false <absolute-primary-file>
```

**Compatibility NOT YET QUALIFIED**: actual tagged binaries and stdout/protocol compatibility must be confirmed using real invocations for each approved binary version. Upstream `master` source inspection alone does **not** establish stable compatibility with a particular release; the exact version string and executable digest are mandatory configuration, not defaults. Unrecognized native output is a refusal, not inferred success. The implementation presently accepts only the common bounded diagnostic subset. Surelog alternative not implemented; no JSON protocol is guessed.

## Fixture and negative-case matrix

`tests/CircuitWeave.EXT04.HdlAnalysis/Program.cs` contains a no-native **contract/protocol simulation** test runner with injectable fake `IHardwareToolBridge` responses. It covers source closure (two modules, literal include macro, generate loop, selected top/defines), version and invocation argv, refusal without explicit approval, machine-readable error vs exit code, unknown top (simulated diagnostic), unknown include, traversal/macro includes, stale manifest/source bytes, mutation during run, foreign diagnostic location, malformed JSON, incorrect version, truncated output, Verible lint findings, no-format-on-lint-error, in-memory candidate and byte-for-byte unchanged original, missing formatter, formatter stderr/error, and denied rulesets. **Fake responses do not prove that actual slang or Verible support or reject the fixtures.**

An additional opt-in `--real` runner, strictly gated by `CW_EXT04_ALLOW_NATIVE=yes` and exact approved slang executable path/hash/version, attempts **real** multifile/macro/generate, invalid token and unknown top cases. No real invocation is permitted in baseline CI, which intentionally has no EDA binary. Real Verible testing and an approved native artifact/SBOM are pending, and are not represented as passed.

## Repro commands / execution log (2026-11-11)

```sh
dotnet --info
dotnet build tests/CircuitWeave.EXT04.HdlAnalysis/CircuitWeave.EXT04.HdlAnalysis.csproj --configuration Release --nologo
dotnet test tests/CircuitWeave.EXT04.HdlAnalysis/CircuitWeave.EXT04.HdlAnalysis.csproj --configuration Release --no-build --nologo
dotnet run --project tests/CircuitWeave.EXT04.HdlAnalysis/CircuitWeave.EXT04.HdlAnalysis.csproj --configuration Release --no-build -- --unit
# Native: requires separately approved PATH/SHA256/version and Linux trust policy
CW_EXT04_ALLOW_NATIVE=yes CW_EXT04_SLANG_PATH=/trusted/absolute/slang CW_EXT04_SLANG_SHA256=<digest> CW_EXT04_SLANG_VERSION_STDOUT=<exact-stdout> dotnet run --project tests/CircuitWeave.EXT04.HdlAnalysis/CircuitWeave.EXT04.HdlAnalysis.csproj --configuration Release -- --real
```

| Check | Local status | Notes |
|---|---|---|
| `dotnet --info` | **BLOCKED** (exit 127) | `dotnet: command not found`; no SDK/target pack provisioned in available container |
| `dotnet build` / `dotnet test` / `dotnet run -- --unit` | **NOT RUN** | .NET 11 absent locally; isolated `ext-cw04-hdl.yml` executes build and real console-negative runner when a PR event starts. `dotnet test` against a console executable is **not** the regression runner |
| Slang/Verible native `--version`, analysis, lint, format | **NOT RUN** | no approved native binaries, pinned versions, digests or launch permissions |
| Native mock negative tests | **NOT RUN** | Source and test harness authored; do not record PASS from source review |
| Tool/fixture exit codes | **N/A (NOT RUN)** | Fake tool cases *specify* 0 and 1; actual OS exits remain unobserved |

**PR CI evidence (2026-11-11):** [EXT04 scoped run #42911299698](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42911299698) completed as **FAILURE**, and its single job failed again on an explicitly requested retry. GitHub's job API reports zero executed steps (`steps=[]`) on both attempts and the job-log endpoint returns HTTP 404 / `BlobNotFound`; **no build or test execution can be established from this failed run**. This is not categorized as a compiler failure or a passed negative test; the underlying CI cause remains unknown. Other baseline workflows on the same head also failed. Actual test count/exit codes remain NOT RUN/unknown. Native tool presence checks with `command -v slang`, `command -v verible-verilog-lint`, `command -v verible-verilog-format` each returned exit 1 (tool absent).

The workflow deliberately reports native tools as **NOT RUN**, not PASS. No claim about full solution green, production quality, accepted RTL or independently verified hardware is made. Native and .NET test checks must be evaluated from the PR CI outcome before promoting readiness.

## Operating systems and supply chain

| Host/target | Compile | Native execution | Status |
|---|---|---|---|
| Linux, .NET 11 | Planned CI on Ubuntu 24.04 | Existing `PinnedProcessToolBridge` only with trusted **root-owned** pinned executable ancestry, user approval and non-writable snapshot | SDK CI pending, **no approved slang/Verible binaries** |
| Windows, .NET 11 | Source may compile | Existing Linux trust implementation cannot be relabeled as Windows isolation | **BLOCKED** native |
| macOS | not evaluated | unqualified native trust policies and path semantics | **BLOCKED** |

The managed code has an SPDX MIT expression reflecting CircuitWeave source style. Actual third-party binaries are **not embedded/redistributed** in this PR. slang upstream `LICENSE` is MIT (Git blob `56a25bef36013ce6a42f8b7946634618f4f9fe74`); Verible upstream `LICENSE` is Apache-2.0 (Git blob `f965edfb0fc8e122503bb1de8e4d51057d746f0d`). These Git blob IDs are **not native executable SHA-256**. Third-party licenses must be rechecked at the selected release, with SPDX inventory, transitive libraries, provenance, NOTICE and SBOM before native distribution or production approval. Verible root `NOTICE` was not found; this must be inspected per selected distribution. No binary redistribution authorization is inferred from repository license alone.

## Threat model / residual blockers

Trust boundaries: untrusted HDL source bytes, include paths, user-controlled SV preprocessor, native compiler executable, native tool diagnostics, and post-run source mapping. Mitigations: explicit operator approval, hashes/manifest, bounded pinned closure, no shell/implicit PATH/network, ToolBridge timeout/cancel/output caps, conservative includes, checked diagnostic locations, no in-place formatter action. Residual risks: TOCTOU between read/hash and native parse; untrusted native parser vulnerabilities; user- or attacker-writable trusted workspace; symlink races; transitive native dynamic libraries; process RAM/CPU beyond bridge runtime; dangerous nested includes or active preprocessor constructs outside conservative scan; text locations from vendor-provided diagnostics are not security proofs. A trusted, OS-isolated snapshot and operator policy remain preconditions for production use.

**No-go / outstanding:**
1. .NET 11 build and runnable negative-test results required from CI (currently NOT RUN locally).
2. Real slang pinned binary (version + executable SHA-256 + dependencies) and validation of exact CLI/JSON against all real positive and negative fixtures.
3. Real Verible lint/format pinned binaries and confirmation of diagnostic and exit behavior, candidate hash/no-write tests.
4. Approved immutable snapshot filesystem + target threat-model and permission review; document native dependencies/SBOM/NOTICE/redistribution before production.
5. Any required changes outside allowlist, e.g., additional ToolBridge OS sandboxing, must be a separate owner-approved package; never silently expand this PR.

**Trust statement:** this package produces untrusted read-only HDL and quality *observations*, not candidate-to-accepted promotion. Only CircuitWeave independent evidence authority can qualify an accepted hardware result after Golden/source/lock/HWIR/RTL/tool/target scoped proof.


## Post-merge audit and corrective follow-up (2026-11-11)

This section audits the **merged** EXT04 PR #65 against the current main tip
`dc638f025bcaf00ad0f2dfd5dfd0595ab6c0232a`. The previous sections are the
historical implementation/CI record of #65; they are not evidence of test PASS.

### Proven findings and corrections

| Issue in merged #65 | Impact | Follow-up correction |
|---|---|---|
| `HdlSourceSnapshot.Input` had writable source arrays and hash/define dictionaries, and `Texts` exposed a mutable dictionary | After validation, a consumer could downcast `IReadOnly*`, replace a source file, define, root, source SHA or source text, and invalidate the supposedly frozen manifest/source mapping | Capture now copies into `ReadOnlyCollection<T>` / `ReadOnlyDictionary<TKey,TValue>`. Callers cannot downcast and mutate the actual snapshot |
| `HdlToolProtocol.InvokeAsync` allowed `Audit=null` or internally inconsistent audit metadata with `Completed=true` | Could create an uncorrelatable raw observation, contrary to exact tool invocation provenance | A nontruncated result now requires valid audit input hash, matching tool ID, binary SHA, exit code and truncation state. Missing/mismatched audit refuses with `CW-HDL-AUDIT` |
| `FileInfo.Length` checked size *before* unbounded `File.ReadAllBytes` | Attacker-modified file growth between stat/read could bypass input byte limit and cause excessive allocation | Bounded stream reads enforce the 8 MiB/file and 32 MiB total limits on bytes actually read, including post-run checks |
| Occurrences of `\`include` / `\`line` inside comments caused false refusals | Normal commented-out code could not be analyzed | A narrow comment remover ignores `//` and `/* */` comments while retaining live quoted include operands; unsupported active directives remain fail-closed |
| Formatting artifact digest bound only paths and source/candidate hashes | Could not distinguish tool versions/approved invocations that produced identical candidate bytes | `cw-ext04-format-candidates/v2` binds full source-set digest, pinned formatter SHA and exact ToolBridge invocation fingerprints; `FormatInvocationDigest` is additive observation metadata |
| Real Verible acceptance harness absent | Verible had only fake-bridge tests and no opt-in native negative case | Opt-in `--real-verible` now covers native invalid token and formatting candidate/unchanged-source checks behind explicit approval, exact paths, SHA-256, versions and Linux ToolBridge policies |

### Updated regression commands and release gates

```sh
dotnet --info
dotnet build tests/CircuitWeave.EXT04.HdlAnalysis/CircuitWeave.EXT04.HdlAnalysis.csproj --configuration Release --nologo
dotnet run --project tests/CircuitWeave.EXT04.HdlAnalysis/CircuitWeave.EXT04.HdlAnalysis.csproj --configuration Release --no-build -- --unit
# Explicit user approval + individually pinned native tools, otherwise this mode FAILS CLOSED:
CW_EXT04_ALLOW_NATIVE=yes \
CW_EXT04_VERIBLE_LINT_PATH=/trusted/bin/verible-verilog-lint \
CW_EXT04_VERIBLE_LINT_SHA256=<actual-sha256> \
CW_EXT04_VERIBLE_LINT_VERSION_STDOUT='<exact-output>' \
CW_EXT04_VERIBLE_FORMAT_PATH=/trusted/bin/verible-verilog-format \
CW_EXT04_VERIBLE_FORMAT_SHA256=<actual-sha256> \
CW_EXT04_VERIBLE_FORMAT_VERSION_STDOUT='<exact-output>' \
dotnet run --project tests/CircuitWeave.EXT04.HdlAnalysis/CircuitWeave.EXT04.HdlAnalysis.csproj --configuration Release -- --real-verible
```

The regression harness now explicitly checks read-only snapshot downcast/caller mutation,
missing/inconsistent audit, overlarge streams, out-of-bounds diagnostic locations,
commented-out and active include directives, source byte budget, preserved original bytes,
formatter invocation digest and native Verible lint/format (when permitted).
Fake `IHardwareToolBridge` cases verify **only the managed gate/protocol**;
they do **not** establish actual EDA compatibility or SystemVerilog semantics.

**Execution status at audit authoring:** local `dotnet` / C# compiler / slang / Verible
are absent, so build, managed negative execution and native EDA invocation are
**NOT RUN**. Original PR #65 Actions had job failures before visible steps/logs;
that does not prove a managed-code failure nor a PASS. New PR CI requires its own
actual step logs and a green negative-runner exit before the managed package can
be accepted. For Linux native operation a separately approved, pinned artifact
and dependencies, root-owned trusted executable ancestry, immutable filesystem
snapshot, SPDX/NOTICE/SBOM/licensing review and real positive/negative invocations
remain required. Windows/macOS native execution, Surelog, universal SV imports
and hardware-equivalence proof are still **BLOCKED / NOT IMPLEMENTED**.

**Residual threat**: read-only wrapper snapshots and bounded reads do not make
untrusted native tools safe; inode/path TOCTOU and preprocessor host filesystem
access need an independently reviewed OS-isolated execution environment outside
this allowlist. No code in this follow-up promotes any HDL observation to
`Verified` or silently modifies RTL.
