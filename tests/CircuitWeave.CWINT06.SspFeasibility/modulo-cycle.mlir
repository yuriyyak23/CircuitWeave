module {
  ssp.instance @cycle of "ModuloProblem" [II<1>] {
    library { operator_type @Add [latency<1>] }
    resource { }
    graph {
      operation<@Add> @a(@b [dist<1>])
      operation<@Add> @b(@a)
    }
  }
}
