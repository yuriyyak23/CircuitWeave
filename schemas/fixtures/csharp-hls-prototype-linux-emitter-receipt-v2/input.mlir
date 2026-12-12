builtin.module {
  hw.module @candidate(in %in_bit: i1) -> (out_bit: i1) {
    hw.output %in_bit : i1
  }
}
