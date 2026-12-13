#!/usr/bin/env python3
"""Independent checks for the SyntheticOnly ALU vector and simulator logs."""

from __future__ import annotations

import argparse
import hashlib
import re
import sys
from pathlib import Path


VECTOR_COUNT = 131_072
LINE_BYTES = 9
EXPECTED_SHA256 = "b3848c05c1c8548428ebfd17e126c10d55382ccffba34a5a7e30e7f0061fbf81"
PASS_MARKER = "PASS-SYNTHETIC-ALU-131072"
FINISH_LINE = "/input/testbench.sv:26: $finish called at 131072 (1s)"
MISMATCH = re.compile(r"Mismatch at ([0-9]+) expected=([0-9a-fA-F]+) got=([0-9a-fA-F]+)")


def fail(message: str) -> "NoReturn":
    raise ValueError(message)


def output_word(index: int) -> int:
    """Ripple full-adder oracle, deliberately independent of the C# table generator."""
    a = (index >> 9) & 0xFF
    b = (index >> 1) & 0xFF
    carry = index & 1
    result = 0
    auxiliary_carry = 0

    for bit in range(8):
        a_bit = (a >> bit) & 1
        b_bit = (b >> bit) & 1
        total_bit = a_bit ^ b_bit ^ carry
        next_carry = (a_bit & b_bit) | (a_bit & carry) | (b_bit & carry)
        result |= total_bit << bit
        if bit == 3:
            auxiliary_carry = next_carry
        carry = next_carry

    parity_xor = 0
    for bit in range(8):
        parity_xor ^= (result >> bit) & 1
    parity_even = parity_xor ^ 1
    outputs = (
        (result << 5)
        | (carry << 4)
        | (auxiliary_carry << 3)
        | ((result == 0) << 2)
        | (((result >> 7) & 1) << 1)
        | parity_even
    )
    return (index << 13) | outputs


def load_vectors(path: Path) -> tuple[bytes, list[int]]:
    try:
        raw = path.read_bytes()
    except OSError as exc:
        fail(f"cannot read vector file {path}: {exc}")

    digest = hashlib.sha256(raw).hexdigest()
    if len(raw) != VECTOR_COUNT * LINE_BYTES:
        fail(f"vector file has {len(raw)} bytes, expected {VECTOR_COUNT * LINE_BYTES}")
    if digest != EXPECTED_SHA256:
        fail(f"vector SHA-256 mismatch: {digest}")

    rows: list[int] = []
    for index in range(VECTOR_COUNT):
        start = index * LINE_BYTES
        line = raw[start : start + LINE_BYTES]
        if line[8] != 0x0A:
            fail(f"line {index + 1} must end with exactly one LF byte")
        digits = line[:8]
        if any(not (0x30 <= char <= 0x39 or 0x61 <= char <= 0x66) for char in digits):
            fail(f"line {index + 1} must contain eight lowercase ASCII hex digits")
        actual = int(digits, 16)
        expected = output_word(index)
        if actual != expected:
            fail(f"vector {index} mismatch: expected {expected:08x}, got {actual:08x}")
        rows.append(actual)
    return raw, rows


def check_positive_log(path: Path) -> None:
    text = read_log(path)
    lines = text.splitlines()
    if lines != [PASS_MARKER, FINISH_LINE]:
        fail(f"{path.name} must contain exactly the pass marker and expected $finish line")


def check_mutant_log(
    path: Path,
    rows: list[int],
    expected_index: int,
    expected_output: int,
    mutated_output: int,
) -> None:
    text = read_log(path)
    if PASS_MARKER in text:
        fail(f"{path.name} unexpectedly contains the positive pass marker")
    matches = list(MISMATCH.finditer(text))
    if len(matches) != 1:
        fail(f"{path.name} must contain exactly one simulator mismatch, found {len(matches)}")
    match = matches[0]
    index = int(match.group(1), 10)
    expected = int(match.group(2), 16)
    got = int(match.group(3), 16)
    if "FATAL:" not in text[: match.start()]:
        fail(f"{path.name} mismatch is not reported as a simulator fatal error")
    if not 0 <= index < VECTOR_COUNT:
        fail(f"mutant mismatch index {index} is outside the vector table")
    vector_expected = rows[index] & 0x1FFF
    if expected != vector_expected:
        fail(
            f"mutant expected value at {index} is {expected:x}, "
            f"but the independently checked vector says {vector_expected:04x}"
        )
    if got == expected:
        fail(f"mutant log reports matching values at {index}")
    if (index, expected, got) != (expected_index, expected_output, mutated_output):
        fail(
            f"{path.name} first failure is {index}/{expected:04x}/{got:04x}, "
            f"expected {expected_index}/{expected_output:04x}/{mutated_output:04x}"
        )


def read_log(path: Path) -> str:
    try:
        return path.read_text(encoding="ascii")
    except (OSError, UnicodeError) as exc:
        fail(f"cannot read ASCII simulator log {path}: {exc}")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output_directory", type=Path, help="directory containing vectors and three simulator logs")
    args = parser.parse_args()
    directory = args.output_directory

    raw, rows = load_vectors(directory / "alu-vectors.hex")
    check_positive_log(directory / "positive.stdout")
    check_mutant_log(directory / "mutant.stdout", rows, 0, 0x0005, 0x0015)
    check_mutant_log(directory / "swap.stdout", rows, 31, 0x0208, 0x0210)
    print(
        f"PASS independent vectors={len(rows)} bytes={len(raw)} "
        f"sha256={hashlib.sha256(raw).hexdigest()} positive={PASS_MARKER} "
        "mutant=0:0005->0015 swap=31:0208->0210"
    )
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except ValueError as exc:
        print(f"FAIL independent ALU check: {exc}", file=sys.stderr)
        raise SystemExit(1)
