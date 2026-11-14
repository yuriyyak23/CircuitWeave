# Bindings v0.2 implementation matrix — PR G1a

Normative source: user-supplied Whitebook v0.2 ZIP, chapter 15 §§15.1–15.8 and Roadmap 03 BIND-001…007. Compact repository chapter 15 is **not** a replacement for the archive. Baseline: main commit 0499379f901f58dd387196b1a7d8c423b205c646. No Golden modifications.

| Method / feature | Requirement | Implementation | Test / evidence | Go criterion |
|---|---|---|---|---|
| HardwareManifestLoader.Load | BIND-001 strict v0.2 | HardwareManifestCodec.LoadFile + Parse | Architecture.Smoke sample, CLI positive | Real .NET 11 CI green |
| Parse.ValidateObject | Unknown/duplicate/required fields, exact strings, enums, versions | HWB0100–0105, HWB0001; nested v0.2 field tables | 11 negative cases | No malformed input admitted |
| Parse.Source | Stable source selector and canonical relative path | commit SHA, required signature fields, nontraversing paths | invalid commit/path/member kind | Invalid selectors refused (not resolved) |
| CanonicalJson, Sha256 | Whitebook §15.7 stable authoring digest | UTF-8, NFC, lexicographic JSON keys, bindingId sort, SHA-256 | roundtrip, reordering and whitespace replay | Byte-identical digest |
| CLI manifest validate | Authoring validation, never acceptance | returns canonical SHA-256 or diagnostic code + exit 2 | positive/negative CI commands | Does not emit RTL |
| HardwareBindingResolver.Resolve | BIND-002/003/004/005/006 exact assembly/body closure and Roslyn symbol | **Not implemented**; fail-closed stub retained | **Not run** | Exact owned method body + helper proof |
| HardwareBindingLockWriter.CreateLock | Source/target/toolchain digests, canonical versioned lock | **Not implemented**; fail-closed stub retained | **Not run** | Stale source/SDK/target invalidates lock |
| HardwareBindingEvidenceGate.Evaluate | BIND-007 and verified evidence checks | **Not implemented**; fail-closed stub retained | **Not run** | Mutations fail and no false promotion |
| HWIR validator and CIRCT/RTL | ALU-001…004 | **Not implemented** | **Not run** | Golden AddWord vs real RTL proof |

Notes: this reader implements the complete **known v0.2 shape** from schemas/bindings.v0.2.schema.json, with stricter canonical paths, digest encoding, uniqueness and input-size policy. It is not a general-purpose JSON Schema draft 2020-12 engine. A v0.3 schema extending ports, faults, memory, clock/reset and handshake requires independent DTO/schema migration tests in a later PR. A digest of the authoring JSON is **not** a bindings.lock.json and grants no verification authority.

Verification in this authoring environment: no dotnet, CIRCT, Verilator or Yosys installed; no restore/build/test/RTL simulation was run locally. GitHub Actions run must be inspected before declaring G1a green. No acceptance of RTL or full CPU synthesizability.
