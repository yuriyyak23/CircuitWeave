#!/usr/bin/env python3
"""Pinned CIRCT SSP feasibility cells with an independent schedule checker."""
from __future__ import annotations

import hashlib
import os
import re
import subprocess
import sys
from pathlib import Path

TOOL_DIR = Path(os.environ.get(
    "CIRCT_SSP_TOOL_DIR",
    "/usr/local/libexec/circuitweave-p00/firtool-1.160.0",
))
CIRCT_OPT = TOOL_DIR / "bin" / "circt-opt"
CIRCT_OPT_SHA256 = "187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e"
SCHEDULING_LIBRARY = TOOL_DIR / "lib" / "libCIRCTScheduling.so"
SCHEDULING_LIBRARY_SHA256 = "8da574733d73dbf553a92e979ea878feb19af8f7ba0cd57fb82ff4cec6028eb8"
ROOT = Path(__file__).resolve().parent


def require(condition: bool, message: str) -> None:
    if not condition:
        raise RuntimeError(message)


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def run_cell(filename: str) -> str:
    source = (ROOT / filename).read_bytes()
    result = subprocess.run(
        [str(CIRCT_OPT), "--ssp-schedule", "--ssp-roundtrip"],
        input=source, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, check=False,
    )
    output = result.stdout.decode("utf-8", errors="replace")
    require(result.returncode == 0, f"{filename}: circt-opt exit {result.returncode}\n{output}")
    return output


def operation_time(output: str, pattern: str) -> int:
    matches = re.findall(pattern, output)
    require(len(matches) == 1, f"expected one scheduled operation matching {pattern!r}\n{output}")
    return int(matches[0])


def main() -> int:
    require(CIRCT_OPT.is_file() and sha256(CIRCT_OPT) == CIRCT_OPT_SHA256,
            "CIRCT_OPT pin mismatch")
    require(SCHEDULING_LIBRARY.is_file() and sha256(SCHEDULING_LIBRARY) == SCHEDULING_LIBRARY_SHA256,
            "libCIRCTScheduling pin mismatch")
    version = subprocess.run([str(CIRCT_OPT), "--version"], stdout=subprocess.PIPE,
                             stderr=subprocess.STDOUT, check=False)
    version_text = version.stdout.decode("utf-8", errors="replace")
    require(version.returncode == 0 and "CIRCT firtool-1.160.0" in version_text,
            f"Unexpected CIRCT version banner\n{version_text}")

    chain = run_cell("acyclic-chain.mlir")
    chain_first = operation_time(chain, r"operation<@Add> @first\(\) uses\[@Alu\] \[t<(\d+)>\]")
    chain_second = operation_time(chain, r"operation<@Add> @second\(%\d+\) uses\[@Alu\] \[t<(\d+)>\]")
    require(chain_second >= chain_first + 1, "acyclic latency dependency violated")

    resource = run_cell("shared-resource.mlir")
    resource_first = operation_time(resource, r"operation<@Add> @first\(\) uses\[@Alu\] \[t<(\d+)>\]")
    resource_second = operation_time(resource, r"operation<@Add> @second\(\) uses\[@Alu\] \[t<(\d+)>\]")
    require(resource_first != resource_second, "limit<1> resource was oversubscribed")

    modulo = run_cell("modulo-cycle.mlir")
    ii_match = re.search(r"\[II<(\d+)>\]", modulo)
    require(ii_match is not None, f"scheduled II missing\n{modulo}")
    ii = int(ii_match.group(1))
    a = operation_time(modulo, r"operation<@Add> @a\(@b \[dist<1>\]\) \[t<(\d+)>\]")
    b = operation_time(modulo, r"operation<@Add> @b\(@a\) \[t<(\d+)>\]")
    # a depends on b with distance 1; b depends on a with distance 0.
    require(b + 1 <= a + ii, "distance-1 recurrence constraint violated")
    require(a + 1 <= b, "distance-0 recurrence constraint violated")

    print("CIRCT-SSP-FEASIBILITY-PASS; version=firtool-1.160.0; cells=chain,shared-resource,modulo")
    print(f"chain startTimes={chain_first},{chain_second} latency=1")
    print(f"sharedResource startTimes={resource_first},{resource_second} limit=1")
    print(f"modulo II={ii} startTimes={a},{b} recurrenceConstraints=2")
    print("Independent Python verifier=PASS; productionAdapter=NotEstablished; qualification=NotRun")
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as error:
        print(f"CIRCT-SSP-FEASIBILITY-FAIL: {error}", file=sys.stderr)
        raise SystemExit(1)
