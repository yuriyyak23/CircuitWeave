# CW-INT-06 checked and wrapping arithmetic

This standalone fixture probes the bounded scalar add/sub profile without the monolithic Roslyn suite. It compares exact-source candidates with separately emitted C# oracle methods over the complete ordered byte domain, validates and byte-round-trips CandidateOnly payloads, and requires checked narrowing forms to refuse. It does not claim general C# overflow support, source provenance, RTL, or 8080 route admission.
