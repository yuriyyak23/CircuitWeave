# Windows Csc zero-output attestation V2 fixture

This is a synthetic positive signature fixture for the additive Core V2 reader. The key is fixture-only and has no production custody. The signed payload adds the canonical `preObservationRequestSha256` and `resolvedOwnedSymbolBindingSha256` to the V1-equivalent run/node, project/Csc capture, analyzer crosswalk, dependency closure, invocation, empty output, isolation, process budget, cleanup and freshness pins.

The V2 reader returns `VerifiedObservationNotAdmitted`. It is not connected to request creation, admission, or a HardwareBridge writer. V1 schema and behavior remain unchanged; the fixture is not evidence about a real build or generator execution.
