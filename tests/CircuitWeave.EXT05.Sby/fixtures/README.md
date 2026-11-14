# EXT05 real-engine input fixtures (NOT EXECUTED)

These are MIT-licensed, illustrative source inputs for an approved external SBY runner:

- `add8.sv` + `assert_add8.sv`: bounded assertion, expected counterexample **UNSAT** / SBY **PASS**.
- `wrong8.sv` + `assert_add8.sv`: injected subtraction mutation, expected counterexample **SAT** / SBY **FAIL** plus `engine_0/trace.vcd`.
- `add8.sv` + `cover_add8.sv`: cover reachability, expected **PASS** plus `engine_0/trace0.vcd`.
- `assumptions.sv`: explicit assumption source; SHA must be pinned independently.

These expectations have **not** been confirmed by an SBY/Yosys/Z3 invocation in this environment. The unit harness uses **synthetic** SBY status/log/VCD text to exercise only adapter logic, never formal correctness. Run real cases only in a reviewed isolated executor that pins SBY plus every Yosys and solver child binary and all dependencies; collect exact versions, artifact hashes, witness and exit codes. No `sby -f`, `PATH` discovery, network installation or workspace execution authorization is supplied by these fixtures.
