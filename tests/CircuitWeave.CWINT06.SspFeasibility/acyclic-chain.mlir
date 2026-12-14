module {
  ssp.instance @chain of "SharedOperatorsProblem" {
    library { operator_type @Add [latency<1>] }
    resource { resource_type @Alu [limit<2>] }
    graph {
      %0 = operation<@Add> @first() uses[@Alu]
      %1 = operation<@Add> @second(%0) uses[@Alu]
    }
  }
}
