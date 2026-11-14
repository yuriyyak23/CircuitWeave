# P01 — Versioned Bindings v0.3 authoring, v0.2 compatibility

## Scope / version pin

Base: `4119439cbab0836d0452a81becd530c663b81887` (main, checked 2026-11-10).
Only the three owned Bindings files, the new v0.3 schema, dedicated P01 tests/workflow
and this P01 note are modified. `Resolvers.cs`, evidence gate, Golden, common test projects,
solution and v0.2 schema remain read-only.

New `hwbindings/v0.3` is **authoring input**, not an admission verdict. DTOs and
`ParseV03` are independent of the v0.2 `Parse` public API, its existing canonicalization,
and the resolver-backed `hwbindings.lock/v0.1`. `ParseVersioned` discriminates authoring
schema versions; `HardwareBindingLockCodec.ParseVersioned` discriminates lock namespaces.

The v0.3 language requires:
- Per-port exact direction, width, signedness and four-state flag, including port kind.
- Explicit latency/II, overflow and fault mode + named fault codes/flag port.
- Clock edge and reset kind/polarity bound to named one-bit input ports for sequential
  hardware; none may be inferred. Combinational bindings forbid clock/reset.
- Memory depth, word width, every physical read/write port, read-during-write policy
  (`oldData` / `newData` / `noChange`) and write collision policy
  (`reject` / `firstPortWins` / `lastPortWins`). `undefined` is refused.
- Named channel valid/ready/payload ports, explicit source/sink and ordering;
  directions are checked against actual ports.
- Case-folded duplicate **JSON member names**, binding IDs, ports, memory ports,
  channels, fault codes and handshake payloads are refused. JSON objects use ordinal
  key sorting; top-level bindings are sorted by binding ID. Memory port and payload
  order remain in the hash when semantically meaningful.

## Lock format and provenance boundary

New `hwbindings.lock/v0.2` is an `HardwareBindingsContractLockV03` with
`qualification: "unqualified"` **only**. It locks a canonical manifest digest,
per-binding hardware digests and an aggregate hardware contract digest;
`RequireCurrentV03` refuses stale changes. It does not assert exact source closure,
resolved symbol, target or independent evidence. The existing resolver-backed
`hwbindings.lock/v0.1` and its hashes and accepted-path contracts are unchanged.

Versioned SHA-256 domains (UTF-8, explicit LF separator):
- `CircuitWeave/bindings-manifest/v0.3\n`
- `CircuitWeave/bindings-hardware/v0.3\n`
- `CircuitWeave/bindings-authoring-lock/v0.2\n`

The legacy `CircuitWeave/<domain>/v1\n` and legacy manifest digest logic are not
modified. `DowngradeV03` refuses with `HWB0304`: v0.2 cannot represent the new
mandatory port/timing/fault/memory/channel fields without losing meaning.
No automatic speculative v0.2 → v0.3 upgrade is provided.

## Requirement → method → positive / negative / mutation → acceptance

| Requirement | Implemented methods | Positive proof of implementation | Negative / mutation | Gate |
|---|---|---|---|---|
| Version discrimination | `ParseVersioned`, `ParseV03` | v0.2 fixture + v0.3 parsed into distinct DTOs | stale v0.4 schema | correct dispatch/refusal |
| Structural schema and strict fields | `ValidateObjectV03`, `ValidateFieldV03` | full fixture and independent Draft 2020-12 check | duplicate/case-folded/unknown/missing/wrong type | no silent defaults |
| Port/timing/clock/reset | `ValidateSemanticsV03` | clocked falling edge, memory rising edge, signedness and four-state retained | missing reset, width/direction, 4-state mutation | typed exactness |
| Memory and collision | `ValidateSemanticsV03` | dual ordered memory ports, explicit RDW | undefined RDW, missing write enable, changed address width | deterministic collision policy |
| Handshake, faults | `ValidateSemanticsV03` | valid/ready + ordered payload, flag/trap/none | missing fault port, unsupported ordering, alias | no implicit signaling |
| Canonical UTF-8, domain hash | `CanonicalJsonV03`, `Sha256V03` | object/binding reorder invariant, byte/digest replay | priority/payload reorder changes digest | deterministic identity |
| No lossy downgrade | `DowngradeV03` | exact v0.3 parsed | downgrade returns HWB0304 | no silent loss |
| Lock schema discrimination | `ParseVersioned`, `ParseAuthoringV03`, `CheckKeysV03`, `ValidateV03` | unqualified lock roundtrip | bad digest, changed schema/qualification, duplicate keys | never verified by lock |
| Contract lock & freshness | `CreateAuthoringV03`, `CanonicalJsonV03`, `Sha256V03`, `RequireCurrentV03` | canonical and SHA replay | memory priority change causes stale HWB0206 | immutable snapshot only |
| Legacy regression | existing `Parse`/`CanonicalJson`/`Sha256`, legacy lock untouched | v0.2 sample replay, prior lock smoke in main | preexisting v0.2 mutations remain unchanged | byte-compatible legacy API |

Diagnostic codes: `HWB0001` unsupported schema;
`HWB0100` invalid JSON; `HWB0101` unknown property;
`HWB0102` duplicate/case-folded property; `HWB0103` missing/invalid semantics;
`HWB0104` colliding binding; `HWB0304` lossy downgrade;
`HWB0206` stale lock; `HWB0207` malformed lock.

## Run log / reproducibility

Fresh main and open PR listing inspected through the authenticated GitHub
connector, branch created from exact `4119439...`. Tool availability in this
execution environment: `git` available but GitHub DNS resolution unavailable;
`dotnet` executable unavailable. Thus local `git fetch`, `dotnet restore`,
`dotnet build`, `dotnet run`, full solution build and formal/RTL checks are
**NOT RUN** locally. Changes are committed through the authenticated GitHub API.
Dedicated CI executes the commands below, reporting its own SDK version and hashes:

```bash
dotnet --version
dotnet restore tests/CircuitWeave.P01.Bindings.Schema/CircuitWeave.P01.Bindings.Schema.csproj
dotnet build tests/CircuitWeave.P01.Bindings.Schema/CircuitWeave.P01.Bindings.Schema.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P01.Bindings.Schema/CircuitWeave.P01.Bindings.Schema.csproj --no-build --no-restore -c Release
python3 -m pip install --disable-pip-version-check jsonschema==4.23.0
python3 tests/CircuitWeave.P01.Bindings.Schema/schema_checks.py
```

CI status and run link must be taken from the live GitHub Actions run.
No synthesis, simulation, independent Golden equivalence, formal proof, RTL
acceptance or HybridCPU-wide claim is made by this PR.

## Deferred integration and Go / No-Go

**GO scope (subject to green CI):** strict, versioned authoring contracts,
canonical unqualified lock snapshots, deterministic failures, stable v0.2 parse.
**NO-GO:** promoting bindings to `verified`, resolver-backed v0.3 locks,
accepted RTL, full HWIR temporal projection or any Golden CPU equivalence.
`INT-02` requires a later serial P01↔P02 integration PR to match exact
per-port semantics against resolved contracts and independently linked evidence;
do not edit P02-owned `Resolvers.cs` in this wave.
