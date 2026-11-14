module empty_prefix_vectors_tb;
  reg [31:0] bundle_length;
  reg [63:0] w0[0:7], w1[0:7];
  reg [7:0] dma_mask, accelerator_mask;
  wire [1:0] prefix_outcome, prefix_failure_kind;
  wire [2:0] prefix_stop_slot;
  reg [1:0] expected_outcome, expected_kind;
  reg [2:0] expected_slot;
  integer fd, count, items;
  reg [4095:0] path;
  raw_bundle_projection dut(
    .bundle_length(bundle_length), .prefix_outcome(prefix_outcome), .prefix_stop_slot(prefix_stop_slot), .prefix_failure_kind(prefix_failure_kind),
    .slot0_word0(w0[0]),.slot0_word1(w1[0]),.slot0_word2(64'b0),.slot0_word3(64'b0),.slot0_dma_present(dma_mask[0]),.slot0_accelerator_present(accelerator_mask[0]),
    .slot1_word0(w0[1]),.slot1_word1(w1[1]),.slot1_word2(64'b0),.slot1_word3(64'b0),.slot1_dma_present(dma_mask[1]),.slot1_accelerator_present(accelerator_mask[1]),
    .slot2_word0(w0[2]),.slot2_word1(w1[2]),.slot2_word2(64'b0),.slot2_word3(64'b0),.slot2_dma_present(dma_mask[2]),.slot2_accelerator_present(accelerator_mask[2]),
    .slot3_word0(w0[3]),.slot3_word1(w1[3]),.slot3_word2(64'b0),.slot3_word3(64'b0),.slot3_dma_present(dma_mask[3]),.slot3_accelerator_present(accelerator_mask[3]),
    .slot4_word0(w0[4]),.slot4_word1(w1[4]),.slot4_word2(64'b0),.slot4_word3(64'b0),.slot4_dma_present(dma_mask[4]),.slot4_accelerator_present(accelerator_mask[4]),
    .slot5_word0(w0[5]),.slot5_word1(w1[5]),.slot5_word2(64'b0),.slot5_word3(64'b0),.slot5_dma_present(dma_mask[5]),.slot5_accelerator_present(accelerator_mask[5]),
    .slot6_word0(w0[6]),.slot6_word1(w1[6]),.slot6_word2(64'b0),.slot6_word3(64'b0),.slot6_dma_present(dma_mask[6]),.slot6_accelerator_present(accelerator_mask[6]),
    .slot7_word0(w0[7]),.slot7_word1(w1[7]),.slot7_word2(64'b0),.slot7_word3(64'b0),.slot7_dma_present(dma_mask[7]),.slot7_accelerator_present(accelerator_mask[7]));
  initial begin
    if (!$value$plusargs("vectors=%s",path)) $fatal(1,"missing vectors");
    fd=$fopen(path,"r"); if (!fd) $fatal(1,"cannot open vectors"); count=0;
    while (!$feof(fd)) begin
      items=$fscanf(fd,"%h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h\n",
        bundle_length,w0[0],w1[0],w0[1],w1[1],w0[2],w1[2],w0[3],w1[3],w0[4],w1[4],w0[5],w1[5],w0[6],w1[6],w0[7],w1[7],
        dma_mask,accelerator_mask,expected_outcome,expected_slot,expected_kind);
      if(items!=22) $fatal(1,"invalid prefix vector: %0d",items); #1;
      if(prefix_outcome !== expected_outcome || prefix_failure_kind !== expected_kind ||
         ((expected_outcome == 1 || expected_outcome == 2) && prefix_stop_slot !== expected_slot))
        $fatal(1,"prefix mismatch case %0d: outcome %0d/%0d slot %0d/%0d kind %0d/%0d",count,prefix_outcome,expected_outcome,prefix_stop_slot,expected_slot,prefix_failure_kind,expected_kind);
      count=count+1;
    end
    if(count!=1028) $fatal(1,"unexpected count");
    $display("PASS: %0d isolated-model prefix vectors",count); $finish;
  end
endmodule
