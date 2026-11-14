# P01 post-merge audit and corrective patch

## Source baseline and scope

Audited merged [P01 PR #20](https://github.com/yuriyyak23/CircuitWeave/pull/20)
against `main` `85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e`.
The original PR is merged; this patch does not reopen or rewrite it.

Exclusive P01 writes only: `HardwareManifestCodec.cs`,
`HardwareBindingLockCodec.cs`, `schemas/bindings.v0.3.schema.json`,
P01 dedicated tests and this P01 report. Existing v0.2 methods, v0.2 schema,
`Resolvers.cs`, P02, Golden ISE, Studio, shared SDK, solution and CI files
remain unchanged.

## Findings and requirements matrix

| ID / Severity | Requirement / confirmed defect | Corrective method | Positive | Negative / mutation | Acceptance |
|---|---|---|---|---|---|
| A-P01-01 / P0 | Authoring lock accepted a modified 64-hex `hardwareDigest` without matching `contractDigest` | `ComputeAuthoringContractDigestV03` and `ValidateV03`; creation and validation share original hash algorithm | existing lock canonical and SHA replay; binding reorder | change valid 64-hex hardwareDigest, change revision, invalid programmatic lock | `HWB0207`; no changes to legacy v0.1 or v0.2 digest domains |
| A-P01-02 / P1 | Nested shared v0.2-shaped objects in v0.3 (toolchain/source/implementation/policy/evidence) reported changed-case duplicate as unknown field `HWB0101` | `CheckCaseFoldedPropertiesV03` recursively pre-scans **v0.3 only** | existing full fixture and canonical replay | duplicate property variants on each shared subtree | always `HWB0102` independently of property order; no v0.2 behavior change |
| A-P01-03 / P1 | `ParseV03` had no strict UTF-8 versioned file entry point, while legacy loader returns v0.2 DTO | additive `LoadFileVersioned`, `LoadFileV03`, `StrictV03Utf8ByteCount` | v0.2 and v0.3 files roundtrip via explicit schema dispatch | invalid UTF-8 file, >4 MiB file, wrong schema, unpaired surrogate | bounded fail-closed `HWB0105/HWB0103/HWB0001/HWB0100` |
| A-P01-04 / P1 | Versioned lock dispatch parsed input unbounded, with no UTF-16 encoding refusal | `StrictVersionedLockByteCount` in `ParseVersioned` and `ParseAuthoringV03` | original lock parse and replay | >4 MiB, malformed UTF-16 | `HWB0207`, legacy `Parse` untouched |
| A-P01-05 / P2 | Schema accepted repeated identical channel payload names while DTO refused them | Draft 2020-12 `uniqueItems: true` for `channel.payloadPorts` | original fixture | repeated payload in schema checker and .NET parser | schema/DTO exact-shape parity |
| A-P01-06 / P1 | Checked overflow could coexist with `faults.mode: none` or with no `overflow` fault code | `ValidateSemanticsV03` plus conditional Draft 2020-12 `hardware.allOf` | clocked checked + trap/overflow fixture | checked/no fault, checked/unrelated code in .NET and Python | fail-closed `HWB0103`; schema refuses inconsistent checked fault |

All digest strings and original canonicalization algorithms remain **unchanged**:
`CircuitWeave/bindings-manifest/v0.3\n`,
`CircuitWeave/bindings-hardware/v0.3\n`,
`CircuitWeave/bindings-authoring-lock/v0.2\n`.
The patch validates an already-stored aggregate digest; it does not invent a
new digest namespace or retroactively elevate locks.

## Remaining qualified limits

The versioned loader uses bounded raw-byte reads to avoid .NET's automatic UTF-16/UTF-32 BOM detection; non-UTF-8 and UTF-8 BOM-prefixed inputs refuse with stable diagnostics. Generic version dispatch detects colliding schemaVersion keys before choosing a version.\n\nThe new lock remains `qualification: unqualified` and **not authenticated**:
a party controlling both entries and digest can recompute them.
The consistency check prevents silent internal mismatch, not deliberate forgery.
Only source/target/independent evidence admission can establish proof.
Verifiable C#→HWIR→RTL timing/equivalence, checked overflow implementation,
full memory read latency/byte enables, and resolver-backed P01↔P02 semantic
comparisons are **out of this parallel patch** and remain blocked at
`INT-02`/`INT-09`. Hardware kind-specific constraints that would change
v0.3 wire compatibility require a separately versioned contract decision.

## Reproducible commands

```bash
git fetch origin main
git switch -c fix/cw-p01-v03-postmerge-audit origin/main
dotnet --version
dotnet restore tests/CircuitWeave.P01.Bindings.Schema/CircuitWeave.P01.Bindings.Schema.csproj
dotnet build tests/CircuitWeave.P01.Bindings.Schema/CircuitWeave.P01.Bindings.Schema.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P01.Bindings.Schema/CircuitWeave.P01.Bindings.Schema.csproj --no-build --no-restore -c Release
python3 -m pip install --disable-pip-version-check jsonschema==4.23.0
python3 tests/CircuitWeave.P01.Bindings.Schema/schema_checks.py
git diff --name-only origin/main...HEAD
```

Local `dotnet` and `git fetch`: NOT RUN (toolchain absent / GitHub DNS
unavailable in local execution container). Commits and branch created through
authenticated GitHub connector. The existing P01 workflow executes the dedicated
commands on GitHub Actions and records tool versions/hashes. Verify actual
head SHA and red/green CI run links in the **new corrective PR body**.

**GO** only for corrected v0.3 authoring parser/lock structural integrity and
strict v0.2 compatibility after green CI. **NO-GO** for evidence qualification,
accepted RTL or any claim of Golden HybridCPU equivalence.
