module {
  ssp.instance @resource of "SharedOperatorsProblem" {
    library { operator_type @Add [latency<1>] }
    resource { resource_type @Alu [limit<1>] }
    graph {
      %0 = operation<@Add> @first() uses[@Alu]
      %1 = operation<@Add> @second() uses[@Alu]
    }
  }
}
