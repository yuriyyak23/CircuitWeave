# Csc FileIO ETW observation v2 shared fixture

This fixture is synthetic. It establishes reader compatibility for a proposed v2 **outer ETW envelope**, not a Windows kernel trace, fresh 8080 evidence, an authenticated collector, or semantic Csc consumption.

- `positive.json` is the canonical positive shape for `circuitweave.csharp-hls-csc-fileio-etw-observation/v2`.
- `expected-pins.json` is caller-supplied run, process and input context. A reader must compare the receipt against these pins and the raw receipt length/SHA.
- `sha256` values are deterministic fixture sentinels. They are not hashes of real source/compiler files.

The contract is closed and bounded. It requires parent/child PID, creation FILETIME and process-key identity; exact run/project/Csc-response pins; AppContainer host success and cleanup facts; zero lost/truncated ETW events; and canonical read ranges covering every allowlisted byte. Input hashes, sizes and last-write timestamps must remain stable before/after. The response file must appear exactly once and its SHA must match the run-bound response pin.

Every accepted parse result is hard-coded `DiagnosticOnly/NotAdmitted`, with `cscConsumption=NotEstablished`, `bytesReturnedIdentity=NotEstablishedByETW`, `collectorAuthentication=NotEstablished`, and `hostOutcomeTrust=SelfAsserted`. Host result/cleanup fields in this unsigned envelope are self-asserted JSON values, not independently authenticated host facts. Full ranges and matching file hashes do not identify the bytes returned by ETW to Csc or authenticate the collector. No request creation, writer, or admission path consumes this result.

The reader must refuse the smoke-only outer `...fileio-etw-observation/v1`, the older inner reducer `...fileio-observation/v2` used alone, unknown versions, duplicate/unknown fields, missing or mismatched pins, incomplete inputs/ranges, event loss, changed input integrity, and every attempted status/claim promotion. There is no legacy fallback.
