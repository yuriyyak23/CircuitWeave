namespace CircuitWeave.IP.External.ReusableIp;

/// <summary>A file observed at the named upstream tag/commit; Git blob IDs are
/// independent, read-only input pins, not evidence of functional equivalence.</summary>
public sealed record ReusableIpFilePin(string Repository, string Path, string GitBlobSha1, string Sha256);
public sealed record ReusableIpPort(string Name, string Direction, string Width);
public sealed record ReusableIpParameter(string Name, string Value);
public sealed record ReusableIpTemporalPolicy(string ClockAndReset, string Latency,
    string Handshake, string ReadWriteCollision, string TargetRestrictions);
public sealed record ReusableIpProfile(string Id, string Repository, string Commit,
    string Release, string TopModule, string LicenseSpdx,
    IReadOnlyList<ReusableIpFilePin> FileClosure,
    IReadOnlyList<ReusableIpPort> Ports, IReadOnlyList<ReusableIpParameter> Parameters,
    ReusableIpTemporalPolicy Temporal);

/// <summary>Manually reviewed, fixed upstream source *candidates*.
/// The closure is the enumerated module/include and license footprint for the
/// selected example, not proof of elaboration, CDC correctness or redistribution.</summary>
public static class PulpReusableIpProfiles
{
    public const string CommonCells = "https://github.com/pulp-platform/common_cells";
    public const string Axi = "https://github.com/pulp-platform/axi";
    public const string CommonCommit = "9ca8a7655f741e7dd5736669a20a301325194c28";
    public const string AxiCommit = "42ca270ebd8bbbc1c64ddc0ca712e722eb9e3f06";
    private const string LicenseBlob = "18e4f67692a9203423564bcd81b8c6c85140e747";
    private const string LicenseSha256 = "6527a46225891b976fa94f634f6ee0cd22e1c7129d6f11c5c98c997627625fc7";

    public static ReusableIpProfile Fifo { get; } = new(
        "pulp.common-cells.fifo-v3", CommonCells, CommonCommit, "v1.39.0",
        "fifo_v3", "SHL-0.51",
        Array.AsReadOnly(new[]
        {
            new ReusableIpFilePin(CommonCells, "src/fifo_v3.sv", "a15b8cf6dbeb6a468de7f889690e4bb9998aa12f", "861ea44cbd3129731b77977da36fb0dac1a1350d7df664a1b4310423e7d272bc"),
            new ReusableIpFilePin(CommonCells, "include/common_cells/assertions.svh", "8d6b21071f355a625818bd9342f178e665094a91", "d39c7afa893656e235b0019233c1bcf12491cd421639791c827cc53236bd4841"),
            new ReusableIpFilePin(CommonCells, "LICENSE", LicenseBlob, LicenseSha256)
        }),
        Array.AsReadOnly(new[]
        {
            new ReusableIpPort("clk_i", "input", "1"),
            new ReusableIpPort("rst_ni", "input", "1"),
            new ReusableIpPort("flush_i", "input", "1"),
            new ReusableIpPort("testmode_i", "input", "1"),
            new ReusableIpPort("full_o", "output", "1"),
            new ReusableIpPort("empty_o", "output", "1"),
            new ReusableIpPort("usage_o", "output", "3"),
            new ReusableIpPort("data_i", "input", "32"),
            new ReusableIpPort("push_i", "input", "1"),
            new ReusableIpPort("data_o", "output", "32"),
            new ReusableIpPort("pop_i", "input", "1")
        }),
        Array.AsReadOnly(new[]
        {
            new ReusableIpParameter("DATA_WIDTH", "32"),
            new ReusableIpParameter("DEPTH", "8"),
            new ReusableIpParameter("FALL_THROUGH", "0"),
            new ReusableIpParameter("dtype", "logic[31:0]"),
            new ReusableIpParameter("ADDR_DEPTH", "3")
        }),
        new ReusableIpTemporalPolicy(
            "posedge clk_i; rst_ni asynchronous active-low; flush_i synchronous pointer clear",
            "data_o reads current head combinationally; accepted push/pop state advances on next rising edge; no fixed transaction latency guarantee",
            "push only when !full_o; pop only when !empty_o; simultaneous push/pop preserves occupancy only when both accepted; FALL_THROUGH=0",
            "memory update and head read occur in the same cycle; read-during-write/collision semantics NOT qualified, including at wrap and full/empty boundaries",
            "No dual-clock/CDC guarantee; DEPTH=8, width=32, type/parameters must be independently elaborated; no FPGA/ASIC target acceptance"));

    public static ReusableIpProfile Cdc { get; } = new(
        "pulp.common-cells.cdc-2phase", CommonCells, CommonCommit, "v1.39.0",
        "cdc_2phase", "SHL-0.51",
        Array.AsReadOnly(new[]
        {
            new ReusableIpFilePin(CommonCells, "src/cdc_2phase.sv", "cf020567879b536a5cb15a44c6c60a88c5b3da13", "178fa59be96b3f16c53ae6cd297a453207c7f434ab58c41346830c0eb8f17d2d"),
            new ReusableIpFilePin(CommonCells, "LICENSE", LicenseBlob, LicenseSha256)
        }),
        Array.AsReadOnly(new[]
        {
            new ReusableIpPort("src_rst_ni", "input", "1"),
            new ReusableIpPort("src_clk_i", "input", "1"),
            new ReusableIpPort("src_data_i", "input", "T"),
            new ReusableIpPort("src_valid_i", "input", "1"),
            new ReusableIpPort("src_ready_o", "output", "1"),
            new ReusableIpPort("dst_rst_ni", "input", "1"),
            new ReusableIpPort("dst_clk_i", "input", "1"),
            new ReusableIpPort("dst_data_o", "output", "T"),
            new ReusableIpPort("dst_valid_o", "output", "1"),
            new ReusableIpPort("dst_ready_i", "input", "1")
        }),
        Array.AsReadOnly(new[] { new ReusableIpParameter("T", "logic (default; user-selected width requires independent elaboration)") }),
        new ReusableIpTemporalPolicy(
            "Two unrelated posedge domains; src/dst reset asserted together for POR, each deasserted synchronously; NO warm reset",
            "Variable CDC handshake latency; at least synchronizer stages; no fixed cycle count across clocks",
            "src_valid_i && src_ready_o; dst_valid_o && dst_ready_i; two-phase request/ack",
            "Not a random-access RAM; no simultaneous memory-port semantics",
            "Requires async req/ack/data max_delay <= min(src clock period,dst clock period), RDC/CDC signoff and physical constraints; not qualified"));

    public static ReusableIpProfile AxiCut { get; } = new(
        "pulp.axi.axi-cut", Axi, AxiCommit, "v0.39.11",
        "axi_cut", "SHL-0.51",
        Array.AsReadOnly(new[]
        {
            new ReusableIpFilePin(Axi, "src/axi_cut.sv", "ace6d7497daa6041b4cd55cfd9c31f4c5da80467", "b1e8e3c8480d9b2b2f5e15c81e40278a98d227e50f6003e68f2d86a98171f9aa"),
            new ReusableIpFilePin(Axi, "src/axi_pkg.sv", "f14d6c36e5afadaed0c8505d32d126797c158d5d", "244bd5cb3c5bc58d786f2ed2f5eeefd910c4fe03a175f4a2888c6a2ea1c430dc"),
            new ReusableIpFilePin(Axi, "src/axi_intf.sv", "273e9baae95dda2a0181fac5ccf4f2d72f022c23", "85dea3129f2f63e6a06d1ee210fa1b76a689694e9f9fb5c489948d7eefd1c0ac"),
            new ReusableIpFilePin(Axi, "include/axi/assign.svh", "927ee67ad463a2aef6483e7679748ccca602ca84", "8d6aa6ecc736515db75bb691e377b64753310c442e107757b99caabdf043b6cd"),
            new ReusableIpFilePin(Axi, "include/axi/typedef.svh", "bd341a059e86d20c3a3c53fd2707a72439b82c7c", "63f095042c9183f977e95307df14ce0baa06b71121491a380af289f8b309482c"),
            new ReusableIpFilePin(Axi, "LICENSE", LicenseBlob, LicenseSha256),
            new ReusableIpFilePin(CommonCells, "src/spill_register.sv", "80ff37f149ae039000df57820682489036de03bd", "97bf85128f538c54c749896b8eee5fcfe4b27c16845d2a17990979a63b09f2ec"),
            new ReusableIpFilePin(CommonCells, "src/spill_register_flushable.sv", "7d07adc5c7beb866d91a74aef028df22bde38cfa", "3285eb2e557f6377de88df91751b0bccdad07b16be9d926314a52a23e964f02c"),
            new ReusableIpFilePin(CommonCells, "include/common_cells/assertions.svh", "8d6b21071f355a625818bd9342f178e665094a91", "d39c7afa893656e235b0019233c1bcf12491cd421639791c827cc53236bd4841"),
            new ReusableIpFilePin(CommonCells, "LICENSE", LicenseBlob, LicenseSha256)
        }),
        Array.AsReadOnly(new[]
        {
            new ReusableIpPort("clk_i", "input", "1"),
            new ReusableIpPort("rst_ni", "input", "1"),
            new ReusableIpPort("slv_req_i", "input", "axi_req_t"),
            new ReusableIpPort("slv_resp_o", "output", "axi_resp_t"),
            new ReusableIpPort("mst_req_o", "output", "axi_req_t"),
            new ReusableIpPort("mst_resp_i", "input", "axi_resp_t")
        }),
        Array.AsReadOnly(new[]
        {
            new ReusableIpParameter("BypassAw", "0"),
            new ReusableIpParameter("BypassW", "0"),
            new ReusableIpParameter("BypassB", "0"),
            new ReusableIpParameter("BypassAr", "0"),
            new ReusableIpParameter("BypassR", "0"),
            new ReusableIpParameter("axi_req_t", "external type: exact address/data/id/user widths not inferred"),
            new ReusableIpParameter("axi_resp_t", "external type: exact address/data/id/user widths not inferred")
        }),
        new ReusableIpTemporalPolicy(
            "posedge clk_i; asynchronous active-low rst_ni; all five channels share one clock",
            "Five two-entry spill registers; elastic latency changes with backpressure; bypass=0; not fixed-latency",
            "Independent AW/W/B/AR/R ready-valid backpressure; payload held while valid&&!ready; no global FIFO ordering proof",
            "Not an AXI memory; cross-channel hazard/ordering/transaction concurrency unverified",
            "Requires externally pinned axi_req_t/axi_resp_t and channel types, AXI protocol assertions, target elaboration; no FPGA/ASIC acceptance"));

    public static IReadOnlyList<ReusableIpProfile> All { get; } =
        Array.AsReadOnly(new[] { Fifo, Cdc, AxiCut });

    public static ReusableIpProfile Get(string id) =>
        All.SingleOrDefault(p => p.Id == id) ??
        throw new IpQualificationException(IpDiagnosticCodes.UnknownProvider, "Unsupported pinned PULP IP: " + id);
}
