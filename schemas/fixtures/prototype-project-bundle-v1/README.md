# Proposed Prototype project-bundle fixture

**Disposition:** `Proposed` · `SyntheticFixtureOnly` · `NotProductionEvidence`.

[`synthetic-candidate.json`](synthetic-candidate.json) is a deterministic,
synthetic positive fixture for the read-only Prototype project-bundle boundary.
Its run, request, capture, producer, source, and symbol pins are fixture values;
they do not identify a real build or trusted producer. The fixture contains no RTL
and explicitly retains `CandidateOnly`, `sourceRevision=NotEstablished`,
`rtl.status=NotRun`, and `sourceToRtl=Unmapped`.

The focused smoke copies these exact bytes to its output, reconstructs the
synthetic expected bundle independently, and requires byte-for-byte equality
before it exercises the reader. This fixture does not establish an accepted ADR,
writer/host contract, source provenance, validator digest, tool isolation, RTL,
Studio publication, or loader acceptance.
