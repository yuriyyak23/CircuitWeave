# EXT08 — Offline FuseSoC CAPI2 / Bender.lock candidate import

**Status:** scoped implementation for review; **NOT proof of build, IP equivalence, source ownership, license entitlement, or deployability**. Source baseline: CircuitWeave main `4457b4f7222b3325154365e43ca30092d0bd51d3`, after merged PR #48 and #49. The source of proof remains `CircuitWeave.IP` (`LocalManifestIpProvider.Qualify`, `FailClosedIpCompatibilityChecker`, independent `IHardwareIpEvidenceAuthority`); this importer creates **no** qualifying provider lock and does not register a new IP registry.

## API and supported subset

- `OfflineFuseSocCatalogReader` accepts **only caller-owned offline bytes**: a complete `OfflineFuseSocSnapshot` with CAPI2 manifest text, its exact SHA-256 and owned source filename/byte/SHA-256 tuples per core. `SnapshotDigest` pins every supplied core and filename/digest, selected root, target and parameter. `ReadAsync` is candidate-only and `ResolveSnapshotAsync` returns an immutable, dependency-first ordered HDL source closure.
- CAPI2 header **exactly** `CAPI=2:`; literal `name: vendor:library:name:X.Y.Z`, `license` from existing allowlist, nested `filesets` with `files`, `file_type` (`verilogSource` or `systemVerilogSource`) and optional `depend` as an exact VLNV list; `targets` with `filesets`, `toplevel` and optional explicit `parameters`; optional `parameters` declarations with bounded `datatype` (`int`, `str`, `bool`) **and required safe `paramtype` (`vlogparam` or `vlogdefine`)**. Exact `int` pins must be canonical signed 64-bit literals; `bool` pins must be lowercase `true` or `false`. Script-, file- and command-line parameter bindings refuse. Every dependency uses target `default` (dependency `toplevel` is optional); root uses caller-selected target and requires a top. Selected source order is fileset/list order **after** dependency closure. Only literal string file entries are supported; `.svh`/`.vh` identify includes.
- `OfflineBenderLockReader` accepts real `Bender.lock` `packages` map entries with `revision` = lowercase 40-hex Git object ID, strict `version` = X.Y.Z, `source.Git` = exact HTTPS `github.com/owner/repo.git` identity, and `dependencies` = literal list or `[]`. It additionally **requires** exact matching `OfflineBenderPackage` package/revision/version/URL/ordered source bytes/SHA-256, an explicit root/target/top and per-package SPDX declaration. The lock **does not encode a source filelist**, so independently acquired source order is mandatory and must not be inferred from the lock. A pinned Git URL is never fetched.
- Each source is hashed from *real supplied bytes* and copied defensively in the importer before use. 1 MiB manifest/lock, 16 MiB single file, 64 MiB total bytes, 128 cores/packages, 2,048 source files, bounded YAML lines/parameters and strict path identities. Duplicate keys, version-family conflicts, missing or recursive dependencies, missing owned files, wrong hashes, unrecognized targets, source drift, case-folded filename aliases and Windows device-name paths refuse. Bender also rejects two package names resolving the same Git URL to different revisions.
- `ExternalIpCompatibilityGate.CompareUnqualified` accepts a separately authored `HardwareIpCandidate` only if core/version/top/license/source closure/dependency digests match; it delegates to existing `FailClosedIpCompatibilityChecker` with **empty evidence**. An exact functional/temporal match is still `Accepted=false`. Independent verification and qualifying artifacts are future work, **not** an implicit promotion.

## Explicitly unsupported / fail closed

No general-purpose YAML/CAPI2 implementation: anchors/aliases, merge keys, tags, inline maps, file metadata objects, `filesets_append`, tool options, conditionals, `provider`, `scripts`, `generators`, VPI, generated files, custom CAPI hooks, arbitrary flows, variables, remote archive URLs and unset parameter defaults all refuse. No Bender `Bender.yml` resolution, `Bender.local` overrides, Git checkout, floating/null/prerelease versions, SSH/HTTP/other hosts, `Path` sources, submodules, local path discovery, URL download or Bender scripts. Strict YAML subset is intentionally smaller than upstream and must not be represented as full compatibility.

No filesystem source lookup takes place inside these classes. The `IsLink` flag rejects a reported symlink/reparse point, but **this is not a cryptographic proof that a caller's acquisition process did not follow a symlink or race on disk**. Before constructing the API arguments, a trusted snapshot producer must enforce safe directory file handles, symlink/reparse-point exclusion, ownership, file provenance, byte limits, and fixed immutable snapshot isolation. Untrusted workspace paths or file/URL strings must never be passed to an ambient path loader. A direct disk-based secure importer is **BLOCKED** pending separate reviewed acquisition API and TOCTOU threat modeling. No file opening, no Python, FuseSoC, Edalize, Bender, shell, subprocess, installation, registry or network effects are implemented here.

## Trust boundaries and supply-chain / NOTICE / SBOM

1. Untrusted metadata -> bounded parser -> frozen pinned source byte tuples -> candidate-only closure. SHA-256 pins **integrity of provided bytes**, not provenance or safety. Dependency SHA-256 pins are the exact pinned manifest/package-content identities; the complete ordered source closure has its own domain-separated SHA-256. Input tool versions **not applicable** because the importer does not invoke tools.
2. Existing `IpLicensePolicy.IsAllowed` rejects unknown SPDX identifiers for the chosen application policy; neither a declared SPDX token nor a Git URL attests licensing. The acquirer must check *each* dependency's actual license files, attribution, modifications, NOTICE and redistribution terms before use. Machine-readable provisional SBOM material: `CorePins`, `OrderedSources`, ordered SHA-256, `ClosureDigest`, root/target/parameters and caller-supplied SPDX data. **No SPDX/CycloneDX SBOM file, vetted NOTICE, qualified IP or redistributable binary is generated.** These remain integration blockers.
3. `FuseSocIpProvider`, P11 `LocalManifestIpProvider`, HWIR, Roslyn, Hardware Bindings, provenance, ToolBridge and independent verifier are untouched. To qualify later, a separately audited `cwip.local/v1` manifest needs exact source/artifact bundles, functional and temporal contract, target-specific pinned native toolchain digest, and independent evidence. Caller cannot use the catalog closure as evidence by itself.

## Tool and OS matrix

| Component | Linux x86_64 (local container) | GitHub CI Ubuntu 24.04 | GitHub CI Windows 2025 |
|---|---|---|---|
| .NET host | Not installed; `dotnet --version` exit **127** | .NET 11 global.json `11.0.100-rc.2.26504.105`, **pending CI** | Same, **pending CI** |
| Offline CAPI2+Bender parser | Build/test **NOT RUN** locally | Build + tests in dedicated workflow, **pending CI** | Build + tests, **pending CI** |
| FuseSoC native binary | Not found; `fusesoc --version` exit **127** | **NOT INVOKED** | **NOT INVOKED** |
| Bender native binary | Not found; `bender --version` exit **127** | **NOT INVOKED** | **NOT INVOKED** |
| Edalize | Not found, **NOT INVOKED** | **NOT INVOKED** | **NOT INVOKED** |

Action supply-chain pins: `actions/checkout@11bd71901bbe5b1630ceea73d27597364c9af683` (v4.2.2), `actions/setup-dotnet@d4c94342e560b34958eacfc5d055d21461ed1c5d` (immutable commit). SDK pin is in repository `global.json`. Native EDA version/hash: **N/A** (zero native launches); future native enablement requires approved separate executable hash+version+OS pin and bounded ToolBridge or isolated sandbox, not PATH.

## Checks

Commands requested for a machine with .NET 11, in `CircuitWeave` root:

```sh
dotnet --info
dotnet restore tests/CircuitWeave.EXT08.IpCatalog/CircuitWeave.EXT08.IpCatalog.csproj
dotnet build tests/CircuitWeave.EXT08.IpCatalog/CircuitWeave.EXT08.IpCatalog.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.EXT08.IpCatalog/CircuitWeave.EXT08.IpCatalog.csproj --no-build -c Release
dotnet test tests/CircuitWeave.EXT08.IpCatalog/CircuitWeave.EXT08.IpCatalog.csproj --no-build -c Release
```

The isolated project is an executable assertion harness (same model as P11): **`dotnet run` executes the tests; `dotnet test` alone is not evidence that assertions ran**. EXT08 CI therefore executes the console harness three times (initial negative suite plus two fresh-process replays), compares output byte-for-byte and requires the exact `EXT08 PASS:` prefix. It does not claim that `dotnet test` runs assertions. It covers CAPI2 valid dependencies/include/parameter/target and negative version conflict, escape, hash drift, caller mutation, symlink flag, recursive/missing/floating dependency, unapproved license, remote/script hook; Bender valid pinned graph and negative lock drift, revision/version drift, unknown URL/shell, cycle, absent local bytes, symlink and SPDX; plus unconditional evidence rejection. Fresh-process deterministic replay is checked through stable closure hashes.

Actual local observations on Linux: `command -v dotnet` not found, `dotnet --version` exit 127; `command -v fusesoc` not found, `fusesoc --version` exit 127; `command -v bender` not found, `bender --version` exit 127. **Build, test, negative tests and EDA invocation: NOT RUN** in this environment, not PASS. Workflow results must be examined before claiming build/test success.


### Actual GitHub Actions attempt

PR #62 triggered `ext-cw08-catalog` run [42910809817](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910809817): both `offline-catalog (ubuntu-24.04)` and `offline-catalog (windows-2025)` concluded **FAILURE before any recorded step** (step arrays empty; run duration four seconds, per-OS billable duration zero). Several pre-existing unrelated workflows on the same head SHA also failed before recorded steps. GitHub job logs were unavailable via the connected API. This is an **unresolved CI infrastructure / scheduling / configuration blocker**, not a C# compiler diagnostic and not a PASS. Do not attribute the root cause without accessible annotations/logs. Retry only after the repository's Actions execution issue is independently addressed.

## Post-merge audit of #62 (2026-11-11)

Starting point: current `main` at `dc638f025bcaf00ad0f2dfd5dfd0595ab6c0232a`, including later independent work in `CircuitWeave.IP`. Original #62 merge commit: `d7afd823918bf9b5c8be0340a73fae03c4adfe93`.

**Findings and repairs (scoped to original EXT08 allowlist):**
1. Compile risk: negative assertion helper required `Action` but many test lambdas returned `Task<T>.Result` property values. Replaced with `Func<object?>` so every returned value is observed; no implicit expression-statement conversion.
2. False negative test: Bender cycle mutation originally constructed a reader without resolving it (dependency-cycle guard runs in `ResolveSnapshotAsync`). The regression now explicitly resolves it and demands the expected diagnostic.
3. Over-refusal: FuseSoC CAPI2 permits dependency targets without a `toplevel`; previously rejected. Root target still must have an exact top.
4. Under-validation: CAPI2 `datatype: int/bool` previously allowed arbitrary safe-looking strings and `paramtype` was ignored. Require a safe declarative binding and parse canonical values; disallow `cmdlinearg`/file forms. Check hidden inactive definitions too.
5. Portability: reject case-insensitive source path collisions and Windows reserved names. Bender rejects conflicting Git revisions for one source URL.
6. Error handling: constructor validates parameter counts/keys and package IDs before dictionary insertion; malformed candidate core pins fail with `IP1125` instead of an unhandled `Single` exception.
7. CI: `dotnet test` for an executable project was not evidence of assertions; now actual harness fresh-process output is compared.

**Reproduction command / environment:** `dotnet --version` => exit 127 (not installed); `fusesoc --version` => exit 127; `bender --version` => exit 127. The source-only audit and test source review are not a successful build. All .NET 11 build/run/tests remain **NOT RUN locally**; native EDA **NOT RUN**. The new PR's CI must be checked independently. Until an actual runner executes the assertions and validates the producer-snapshot acquisition boundary, this implementation remains **BLOCKED for release/qualification**.

### Post-merge audit CI observation (draft #72)

The follow-up [EXT08 run 43018881437](https://github.com/yuriyyak23/CircuitWeave/actions/runs/43018881437) concluded **FAILURE** for both Ubuntu 24.04 and Windows 2025 before any recorded steps; several unrelated repository workflows also concluded failure. GitHub job log retrieval returned `BlobNotFound` (404). This is **not** a successful compile, nor is it proof of a C# compile failure: no compiler output was produced. The pipeline / account runner availability remains a **BLOCKER** and the scoped code/tests are **NOT RUN** on GitHub.

## Upstream references

- FuseSoC CAPI2 spec: https://fusesoc.readthedocs.io/en/stable/ref/capi2.html
- FuseSoC core files: https://fusesoc.readthedocs.io/en/stable/user/build_system/core_files.html
- Bender lockfile and tooling: https://github.com/pulp-platform/bender
- Bender version resolution: https://pulp-platform.github.io/bender/dependencies.html
- Edalize: https://github.com/olofk/edalize
- Own architectural boundary: `docs/roadmap/circuitweave/09_External_Tool_Adoption_2026-11-10.md`; `src/CircuitWeave.IP/LocalIpQualification.cs`.
