# P11 — Exact local IP catalog qualification (bounded profile)

Branch: `feat/cw-p11-ip-provider-qualification` → `main`. Base observed 2026-11-10: `4119439cbab0836d0452a81becd530c663b81887`.

## Actual implementation and authority boundary

Only `src/CircuitWeave.IP/**` is changed in production code. Existing IP contracts, HWIR,
Bindings, solution, shared CI and other projects are untouched. All existing
`IHardwareIpProvider` / `IHardwareIpCompatibilityChecker` entry points remain available.

- `IpLocalManifestCodec`: strict `cwip.local/v1` JSON parsing (duplicate/unknown fields,
  strict enum strings), exact numeric `X.Y.Z` versions (no `latest`, ranges, floating pins),
  canonical ordering of ports/dependencies/evidence, domain-separated SHA-256.
  Catalog input is local JSON text (bounded to 1 MiB, 256 ports, 256 dependencies,
  128 evidence pins), with **no network resolution**.
- `LocalManifestIpProvider.Query`: deterministic local metadata discovery only; does not
  present an empty fake candidate or certify a discovered candidate.
- `FailClosedIpCompatibilityChecker.Compare`: exact semantic ID, module kind,
  overflow/fault policy, full named port tuple (direction, width, signedness,
  four-state, signal kind, clock domain), reset tuple, latency/II/clock domain,
  memory geometry/RDW/latency/clock/byte-enable, exact target name/family/backend/
  technology/toolchain digest, license SPDX allowlist, source SHA-256,
  dependency pins, evidence reference pins and injected external evidence authority.
- `IpLocalManifestCodec.VerifyArtifacts`: hashes actual, explicitly passed local
  source and versioned dependency bytes against their declared SHA-256 pins,
  with a 64 MiB total budget. No implicit path traversal, file lookup or network.
- `LocalManifestIpProvider.Qualify`: requires a registered canonical manifest,
  real source/dependency payload bytes, explicit evidence references and a
  provided independent authority that checks the proof payloads. Its output includes a deterministic provider lock digest;
  the legacy `Resolve(candidate, target)` refuses, since it has no evidence parameter.
- `IpProviderLockCodec`: schema `cwip.provider-lock/v1`, domain-separated
  canonical SHA-256 over provider/version/core, manifest identity, target,
  exact versioned dependency pins and evidence links. Verify rejects mutation.
- `DeterministicIpProviderRegistry`: exact IDs, duplicate rejection.
  FuseSoC/IP-XACT/PULP/OpenTitan/Intel/ASIC/PeakRDL/reggen adapters all
  throw typed `IP1106` until a qualified no-network implementation is provided.

### Bounded profile and explicit No-Go

**Only purely combinational, zero-latency, II=1, explicit typed ports, exact local target
and digest-pinned dependencies can be considered for local qualification.**
The current shared `HwHardwareContract` cannot encode clock edge, reset-to-edge relation,
channel handshake/backpressure/order or memory collision arbitration. Clocked,
handshake and RAM instances are refused (IP1115–IP1117); mere equality of a
`HwMemoryContract.ReadDuringWrite` is not complete memory qualification. These
fields must be proposed for P01 schema integration in a **later serial integration PR**,
not introduced by modifying shared contracts here.

The SDK host compilation, a manifest checksum, the default SPDX allowlist,
or metadata evidence references do not establish IP ownership, usable commercial
license entitlements, or RTL equivalence. `FailClosedIpCompatibilityChecker`
without an injected evidence authority always fails the evidence axis. A provided
authority is responsible for validating independent evidence **payloads**, not
relying on a manifest's self-attestation. The P11 executable tests use a clearly
marked *synthetic fixture authority*, **not a production verifier**; thus their
positive test validates gating and pin linkage only. **NO-GO** for CPU instances,
external providers, and unproven independent equivalence. **Conditional GO**
for local manifest-based metadata qualification *only after* a real external
evidence authority validates immutable proof artifacts.

### Diagnostic catalog

| Code | Meaning |
|---|---|
| IP1101 / IP1102 | malformed manifest or unmapped field |
| IP1103 / IP1104 | noncanonical SHA-256 pin / unapproved or unknown SPDX |
| IP1105 | exact target/technology/toolchain mismatch |
| IP1106 / IP1107 / IP1108 | unsupported provider / unknown provider / duplicate provider |
| IP1110 / IP1111 | semantic policy mismatch / full typed-port mismatch |
| IP1112 / IP1113 / IP1114 | temporal / reset / memory geometry-RDW mismatch |
| IP1115 / IP1116 / IP1117 | handshake / clock-edge / RAM-collision contract absent |
| IP1118 / IP1119 / IP1120 | source / dependency / canonical manifest drift |
| IP1121 / IP1122 / IP1123 | missing evidence / linkage mismatch / authority refusal |
| IP1124 / IP1125 | provider lock mutation / candidate not in exact catalog |

### Method → requirement → implementation → test → acceptance gate

| Method | Requirement / implementation | Positive / negative / mutation test | Gate |
|---|---|---|---|
| `IpLocalManifestCodec.Parse/Validate` | no-network exact-version, strict JSON, bounded manifest, fully pinned target/source/deps | canonical roundtrip; duplicate/unknown field, schema, unsupported license, bad digest, floating version, oversized input, target mutation | invalid input always throws typed diagnostic |
| `IpLocalManifestCodec.VerifyArtifacts` | source/dependency bytes rehashed, exact version and byte budget | valid synthetic bytes; missing/change source, missing/change/version-drift dependency | no lock from metadata-only digest pins |
| `CanonicalJson/Digest` | sorted named collections, domain-separated SHA-256 | port permutation invariant; source and version mutations; 10 repeated digests | stable and mutation-sensitive |
| `FailClosedIpCompatibilityChecker.Compare` | six-axis comparison, fail-closed on missing protocol fields | combinational fixture positive; width, direction, clock, reset, latency/II, handshake, memory collision, license, target, source, deps, evidence mutations | no false positive; stable diagnostics |
| `LocalManifestIpProvider.Query` | actual manifest candidates only, deterministic sorting | one exact match; empty for wrong target | never a synthetic placeholder candidate |
| `LocalManifestIpProvider.Qualify/Resolve` | actual bytes, explicit independently verified evidence and exact catalog membership | positive fixture authority; absent bytes/evidence, default deny, stale catalog digest; legacy Resolve refusal | only payload-checked, evidence-bound lock |
| `IpProviderLockCodec.Create/Digest/Verify` | canonical provider/target/dependency/evidence lock | successful verification; target, dependency and lock hash mutations | stale lock rejected |
| `DeterministicIpProviderRegistry.Resolve` | exact known provider | local lookup; case mismatch and duplicates | stable typed rejection |
| `HardwareIpProviderBase.Query/Resolve` | external backend unavailable | FuseSoC refusal | no unqualified provider candidate |

## Reproduction / evidence

Dedicated executable test project: `tests/CircuitWeave.P11.IP/CircuitWeave.P11.IP.csproj`.
Dedicated workflow: `.github/workflows/cw-p11-ip.yml`.

```bash
git fetch origin main
git switch feat/cw-p11-ip-provider-qualification
git diff --name-only origin/main...HEAD
dotnet --info
dotnet restore tests/CircuitWeave.P11.IP/CircuitWeave.P11.IP.csproj
dotnet build tests/CircuitWeave.P11.IP/CircuitWeave.P11.IP.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P11.IP/CircuitWeave.P11.IP.csproj --no-build -c Release
dotnet run --project tests/CircuitWeave.P11.IP/CircuitWeave.P11.IP.csproj --no-build -c Release
```

Run log as of initial authoring: GitHub main snapshot **confirmed**;
GitHub code changes **committed**. Local `dotnet --info`, restore,
build, smoke and full solution build **NOT RUN** (execution sandbox
has no `dotnet` binary or GitHub networking). GitHub workflow outcome
must be recorded from the actual Actions run; absent a run, status
is **NOT RUN**, not green. The standalone project uses an executable
smoke runner, not an xUnit/MSTest test runner; `dotnet test` is
**NOT APPLICABLE**. No CIRCT, Icarus, formal or CPU proof run was performed.

## Integration gates

- **P01 → INT-02 / INT-11**: versioned shared timing/handshake,
  clock-edge/reset and per-port memory collision contract, with precise
  canonical names and independent evidence references. P11 does not
  modify `CircuitWeave.Contracts`, `CircuitWeave.Bindings`, HWIR or schema.
- **P06 / P07**: independent authority must verify the physical proof
  artifacts and chain their source→HWIR→RTL→tool→target digests to an
  immutable provider lock. Test fixture authority is not such an adapter.
- **INT-11 / INT-12**: no CPU or FPGA/ASIC instantiation claim before
  cycle-level proof, license rights, source ownership, and target-specific
  toolchain qualification.

No auto-merge. A green compilation or smoke runner does not prove RTL equivalence.
