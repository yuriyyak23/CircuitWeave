# Windows Csc zero-output v1 shared reader fixture

These three files are shared byte fixtures for independent Core and universal HardwareBridge readers of the proposed `circuitweave.windows-csc-generator-observation-attestation/v1` envelope.

- `positive-attestation.json` is a synthetic root-only zero-output attestation, signed by an ephemeral P-256 test key that was discarded after fixture generation. Its key id is `fixture-only-key-v1`; it is not a production or deployment trust identity.
- `trusted-public-key.pem` and `external-pins.json` are test inputs, each guarded by hard-coded SHA-256 values in both readers' fixtures.
- Positive vector hashes: attestation `1dc8fbaec64d03e83b87f0e8db7929402fe86e0cdef2bee27aabcd66a9c651a5`; external pins `200a6c53dcd1d35b514c31cfed99c1b0c328619bb6c7625ec56885585c691850`; public key `697d873ded50ff03e312507c4db4043636be5f18dbb0ebd56ce877e56daeaa4a`.

The fixture proves only reader interoperability. Both readers must return `VerifiedObservationNotAdmitted`; it does not represent a real 8080 Csc run, establish generator callbacks, satisfy `CWHLS1017`, approve ADR-0023, or authorize a writer/host route.
