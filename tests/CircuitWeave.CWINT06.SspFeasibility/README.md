# CW-INT-06 · CIRCT SSP feasibility

These pipe-only cells check whether the pinned CIRCT CLI can schedule a tiny acyclic dependency, a shared operator with limit 1, and a two-node modulo recurrence. They are local feasibility diagnostics. The Python verifier checks tool and scheduling-library SHA-256 pins, tool version, dependence latency, resource overlap and both modulo recurrence inequalities.

Run under Ubuntu/WSL with the pinned runtime installed at /usr/local/libexec/circuitweave-p00/firtool-1.160.0:

    python3 tests/CircuitWeave.CWINT06.SspFeasibility/verify_ssp.py

This does not validate CIRCT's native scheduler independently, select a production scheduling API, connect source BIR to SSP, or prove clock, memory-port or implementation timing semantics. Keep the output FeasibilityOnly/DiagnosticOnly.
