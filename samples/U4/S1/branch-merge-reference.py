#!/usr/bin/env python3
"""Independent reference for the proposed pure U4 S1 branch-merge slice."""

MASK8 = 0xFF


def signed8(bits: int) -> int:
    bits &= MASK8
    return bits - 0x100 if bits & 0x80 else bits


def reference_select(x_bits: int, left: int, right: int) -> int:
    """Model C# sbyte x, byte operands, and unchecked byte narrowing."""
    x = signed8(x_bits)
    left &= MASK8
    right &= MASK8

    # C# promotes byte operands to signed Int32 before addition/subtraction.
    if x < 0:
        merged = left + right
    else:
        merged = left - right
    return merged & MASK8


def mutated_swapped_edges(x_bits: int, left: int, right: int) -> int:
    """Intentional bug: connect the true and false branch values backwards."""
    x = signed8(x_bits)
    left &= MASK8
    right &= MASK8
    merged = left - right if x < 0 else left + right
    return merged & MASK8


def mutated_zero_extend_condition(x_bits: int, left: int, right: int) -> int:
    """Intentional bug: compare sbyte bits as unsigned instead of signed."""
    left &= MASK8
    right &= MASK8
    merged = left + right if (x_bits & MASK8) < 0 else left - right
    return merged & MASK8


def main() -> None:
    vectors = 0
    swapped_mismatches = 0
    signedness_mismatches = 0
    for x_bits in range(256):
        for left in range(256):
            for right in range(256):
                expected = reference_select(x_bits, left, right)
                swapped_mismatches += mutated_swapped_edges(x_bits, left, right) != expected
                signedness_mismatches += mutated_zero_extend_condition(x_bits, left, right) != expected
                vectors += 1

    assert vectors == 256 ** 3
    assert swapped_mismatches > 0
    assert signedness_mismatches > 0
    print(f"reference vectors={vectors} PASS")
    print(f"swapped-edge mutant mismatches={swapped_mismatches} DETECTED")
    print(f"zero-extended-condition mutant mismatches={signedness_mismatches} DETECTED")


if __name__ == "__main__":
    main()
