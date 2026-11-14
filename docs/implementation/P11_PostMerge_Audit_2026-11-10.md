# P11 post-merge audit — fail-closed metadata and catalog integrity

**Scope:** follow-up to merged [P11 PR #23](https://github.com/yuriyyak23/CircuitWeave/pull/23).
**Main audited:** `85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e` on 2026-11-10.
**Ownership:** only `src/CircuitWeave.IP/**`, `tests/CircuitWeave.P11.IP/**`,
`.github/workflows/cw-p11-ip.yml`, `docs/implementation/P11_*.md`.

## Verified baseline

The merged P11 work already passes [cw-p11-ip run #42749809282](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42749809282) on its final head `4519241c05427c5ad0d6513596de09e1c12f479f`. This demonstrates a runnable .NET 11 smoke, *not* independently verified IP/RTL or CPU integration.

## Findings and fixes

| ID / severity | Audit finding | Correction | Gate |
|---|---|---|---|
| A1 / high | `JsonSerializer` allows omitted positional/default arguments (e.g. overflow, faults, signedness, four-state, clock-domain), silently accepting a different source contract | `IpLocalManifestCodec.Parse` recursively checks **presence** of every semantic property, including required explicit nulls; no implicit defaulting | missing-field negative tests for contract, timing, bit type, target |
| A2 / high | Deserialized `IReadOnlyList<T>` is not guaranteed immutable. Catalog `Query` returned same mutable lists as the provider uses | `LocalManifestIpProvider` freezes manifest nested port/dependency/evidence lists and candidate digest pins before registration, and resolved evidence snapshots are read-only | casts to `IList<T>` reject mutations, registered catalog remains consistent |
| A3 / high | Only identical SHA-256 manifests were deduplicated; same provider/core/version/target could represent multiple different topmodules/RTLs | Refuse repeated logical identity `(Provider, CoreId, Version, Target)` with typed `IP1125` | conflicting topmodule mutation refused; distinct exact versions stable |
| A4 / high | Equal but unsupported four-state, mixed signedness, inout or zero-output contracts could be considered compatible | `Compare` explicitly rejects these combinations (`IP1111`) while preserving explicit full port equality | mutations to direction, signedness, state and empty output |
| A5 / medium | Malformed memory/reset shapes and unbounded port widths were not rejected at manifest admission | Check enum/value/shape/width/clock-domain constraints (width 1–4096) | bad-width negative test; existing clock/memory refusals remain |
| A6 / high | Public provider-lock digest API could hash an empty-evidence or malformed lock; created lock exposed mutable digest arrays | Require at least one functional-or-better proof reference for lock creation; validate all lock metadata and make lock collections immutable | empty proof, mutated lock, wrong level, mutation-attempt tests |
| A7 / medium | Proof authority was invoked even after a different admission dimension or evidence linkage failed | `Compare` calls authority only for fully eligible metadata; failure or exception stays fail-closed | spy authority remains uncalled after bad semantic ID or proof digest |
| A8 / high | Malformed caller-provided nested lists (null ports, manifest dependencies, proof entries or provider lock fields) could throw untyped `NullReferenceException` or allocate unbounded sort buffers | Typed rejection before sorting, stop using invalid manifests after validation, bound direct ports/lock/proof lists | null/oversized payload mutation tests, stable `IP1111/IP1119/IP1122/IP1124` |
| A9 / medium | The local provider catalog had no entry-count budget | Refuse more than 128 distinct manifest entries while maintaining exact versions | 129-version catalog negative test, `IP1125` |
| A10 / high | The provider-lock API could serialize/hash in-memory DTOs but had no strict import path to replay a persisted lock without bypassing the codec | Add `IpProviderLockCodec.Parse`: mandatory JSON keys, duplicate/unknown rejection, metadata validation and read-only snapshots | canonical lock import/Verify; missing/duplicate/unknown lock mutations, `IP1124` |
| A11 / high | Named ports were compared order-independently against the request but order-dependently against the canonical manifest; Resolve then returned the caller's potentially mutable candidate object | Compare sorted named-port tuples consistently; Resolve returns the pinned frozen catalog candidate | port permutation accepted with same digest, post-resolution mutation cannot rewrite qualified candidate |

### Explicit protocol limits

The existing `HwHardwareContract` is still insufficient for clock edge,
channel handshake/backpressure or multiport RAM collision arbitration.
P11 still **refuses** clocked, memory and channel IP (`IP1115–IP1117`)
rather than inferring their behavior. The local manifest catalog does
not supply source ownership or legal proof, and the fixture evidence
authority is **synthetic**, not independently executed verification.

**GO only for** deterministic, strictly pinned **local combinational metadata
qualification** when an external independent evidence authority is supplied.
**NO-GO** for CPU, clocked/RAM IP, unsupported providers (FuseSoC, IP-XACT,
vendor IP), external binding acceptance or claiming RTL equivalence.

## Method → requirement → test → gate

| Changed method | Requirement | Regression tests | Acceptance |
|---|---|---|---|
| `IpLocalManifestCodec.Parse/RequireFields/RequireExplicitContractFields` | No unspecified functional, fault, width, timing or target default | missing overflow, faults, reset, memory, timing, ports, signedness, four-state, width, clockDomain, technology, semanticId | **IP1101** refusal |
| `IpLocalManifestCodec.Validate` | Fully bounded, valid typed metadata | oversized width mutation; original invalid source, license, dependency tests | **IP1101/1119** refusal |
| `LocalManifestIpProvider.FreezeManifest/Query` | Catalog cannot be mutated through returned objects | cast-to-IList mutation attempts, query stable afterwards | immutable snapshots |
| `LocalManifestIpProvider.ctor` | No conflicting core+version+target identity, bounded catalog | altered topModule conflict, distinct version stable ordering, 129-entry catalog | **IP1125** refusal |
| `LocalManifestIpProvider.Qualify` | Resolved candidate and evidence are canonical immutable catalog snapshots | attempt to mutate resolved evidence; changed caller-owned port array after resolution; original real source/dependency byte mutations | no mutable caller data escapes resolution |
| `FailClosedIpCompatibilityChecker.Compare` / `IpCompatibilityEngine.Compare` | Order-independent exact named-port contract; bounded profile, defer authority until all gates pass; fail closed on malformed caller data | named-port permutation positive; inout/four-state/mixed/empty output, null/257 ports, malformed manifest/deps/proofs, 129 proof entries, spy authority | exact match or **IP1111/1119/1122/1123** fail-closed |
| `IpProviderLockCodec.Parse/Create/CanonicalJson/Digest/Verify` | Strict persisted-lock import with explicit fields, canonical hash replay, bounded source+target+dependency+proof-linked immutable lock metadata | persisted lock roundtrip; omitted nested keys, unknown/duplicate JSON keys; empty/null evidence, wrong proof level, mutable collections, bad version, null lock, 257 deps | **IP1121/1122/1124** refusal |

## Reproduction (dedicated CI)

```sh
git fetch origin main
git diff --name-only origin/main...HEAD
dotnet --info
dotnet restore tests/CircuitWeave.P11.IP/CircuitWeave.P11.IP.csproj
dotnet build tests/CircuitWeave.P11.IP/CircuitWeave.P11.IP.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P11.IP/CircuitWeave.P11.IP.csproj --no-build -c Release
dotnet run --project tests/CircuitWeave.P11.IP/CircuitWeave.P11.IP.csproj --no-build -c Release
```

Use the existing dedicated `.github/workflows/cw-p11-ip.yml`, which runs
restore, build, positive/negative/mutation smoke and fresh-process replay
for changes inside this PR's allowlist. The smoke executable is not a
`dotnet test` framework project. Full solution build is optional and
must be explicitly reported if run.

**Execution log at authoring:** previous PR #23 head CI **SUCCESS** (72 checks per process, run #42749809282, .NET SDK 11.0.100-rc.2.26504.105);
current audit build/smoke CI **NOT RUN until GitHub Actions reports a result**;
local sandbox `dotnet` **NOT AVAILABLE**; tool synthesis/RTL equivalence/CPU
proof **NOT RUN**. The final PR body must report actual head SHA and
CI run statuses. Neither code review nor green host build is hardware proof.
