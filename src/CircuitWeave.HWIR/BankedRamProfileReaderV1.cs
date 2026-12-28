using System.Collections.Immutable;
using System.Text;
using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

// Internal draft wire profile. It is not an hwir/v0.1 node or an admitted design.
internal sealed record BankedRamProfileV1(string Id, string Clock, string ReadAddress,
    string ReadEnable, string WriteAddress, string WriteData, string WriteEnable,
    HwReadDuringWrite Collision, ImmutableArray<ImmutableArray<byte>> Banks);

internal static class BankedRamProfileReaderV1
{
    private static readonly HashSet<string> ReservedSvIdentifiers = new(
        ("always always_comb always_ff always_latch and assign automatic begin buf bufif0 bufif1 " +
         "case casex casez cell cmos config deassign default defparam design disable edge else " +
         "end endcase endconfig endfunction endgenerate endmodule endpackage endprimitive " +
         "endprogram endproperty endsequence endtask enum event for force foreach forever fork " +
         "function generate genvar if iff import inout input inside instance integer interface " +
         "join join_any join_none local localparam logic macromodule modport module nand negedge " +
         "nor not or output package parameter pmos posedge primitive priority program property " +
         "pull0 pull1 pulldown pullup rand randc reg release repeat return rnmos rpmos " +
         "scalared sequence signed specify specparam static string struct supply0 supply1 " +
         "table task time tran tranif0 tranif1 tri tri0 tri1 triand trior trireg type typedef " +
         "union unique unsigned use uwire var vectored virtual void wait wand weak0 weak1 " +
         "while wire with wor xnor xor " +
         // Remaining IEEE 1800 keyword families omitted by the legacy narrow
         // reject-set. Names like 'bit', 'int', 'clocking' and 'class' are
         // valid HWIR identifiers but invalid unescaped SV module/port names.
         "accept_on alias before bind bins binsof bit break byte checker chandle " +
         "class clocking const constraint context continue cover covergroup " +
         "coverpoint cross dist do endchecker endclass endclocking endgroup " +
         "endtable expect extends extern final first_match implements implies " +
         "int intersect let liblist library longint matches nettype new " +
         "nexttime null priority protected pure randcase randsequence real " +
         "realtime ref reject_on restrict s_always s_eventually s_nexttime " +
         "s_until s_until_with shortint shortreal soft solve std strong super " +
         "sync_accept_on sync_reject_on tagged this throughout timeprecision " +
         "timeunit unique0 until until_with untyped weak wildcard " +
         "pulsestyle_onevent pulsestyle_ondetect showcancelled noshowcancelled " +
         "specify endspecify endgenerate endprimitive endconfig endmodule " +
         "endfunction endtask endproperty endsequence join_none localparam " +
         // Verilog primitive, strength, timing and SV assertion/coverage tokens.
         "assert assume initial highz0 highz1 large medium small nmos " +
         "notif0 notif1 rcmos rtran rtranif0 rtranif1 strong0 strong1 " +
         "endinterface endspecify export packed wait_order ignore_bins illegal_bins " +
         "interconnect " +
         "endgenerate endprimitive endtable endclocking endclass").Split(' ', StringSplitOptions.RemoveEmptyEntries),
        StringComparer.Ordinal);

    private static ReadOnlySpan<byte> Header => "CW-BANKED-RAM-V1\n"u8;

    // Canonical encoding is internal to the draft profile and does not publish HWIR.
    internal static byte[] Encode(BankedRamProfileV1 profile, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(profile);
        token.ThrowIfCancellationRequested();
        string[] ids = [profile.Id, profile.Clock, profile.ReadAddress, profile.ReadEnable,
            profile.WriteAddress, profile.WriteData, profile.WriteEnable];
        if (profile.Banks.IsDefault || profile.Banks.Length != BankedRamImageReaderV1.BankCount ||
            profile.Banks.Any(bank => bank.IsDefault || bank.Length != BankedRamImageReaderV1.BankSize))
            throw new InvalidDataException("Invalid bank geometry.");
        using MemoryStream stream = new();
        stream.Write(Header);
        foreach (string id in ids)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(id) || id.Length > 64 || id.Any(c => c > 127))
                throw new InvalidDataException("Invalid RAM identifier.");
            byte[] bytes = Encoding.ASCII.GetBytes(id);
            stream.WriteByte((byte)bytes.Length);
            stream.Write(bytes);
        }
        stream.WriteByte(profile.Collision switch
        {
            HwReadDuringWrite.OldData => 0,
            HwReadDuringWrite.NewData => 1,
            HwReadDuringWrite.NoChange => 2,
            _ => throw new InvalidDataException("Unsupported read-during-write mode.")
        });
        stream.Write("CW-RAM-IMAGE-V1\n"u8);
        foreach (var bank in profile.Banks)
        {
            token.ThrowIfCancellationRequested();
            stream.Write(bank.AsSpan());
        }
        byte[] result = stream.ToArray();
        _ = Read(result, token);
        return result;
    }
    // Seven length-prefixed ASCII identifiers, one collision byte, then the image envelope.
    internal static BankedRamProfileV1 Read(ReadOnlySpan<byte> input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (input.Length < Header.Length || !input[..Header.Length].SequenceEqual(Header))
            throw new InvalidDataException("Unsupported banked RAM profile version.");
        int offset = Header.Length;
        string[] ids = new string[7];
        for (int i = 0; i < ids.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (offset >= input.Length) throw new InvalidDataException("Missing RAM identifier.");
            int length = input[offset++];
            if (length is < 1 or > 64 || input.Length - offset < length)
                throw new InvalidDataException("Invalid RAM identifier length.");
            ReadOnlySpan<byte> bytes = input.Slice(offset, length);
            for (int j = 0; j < bytes.Length; j++)
                if (!(bytes[j] is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or (byte)'_' ||
                    j > 0 && bytes[j] is >= (byte)'0' and <= (byte)'9'))
                    throw new InvalidDataException("Invalid RAM identifier.");
            ids[i] = Encoding.ASCII.GetString(bytes);
            if (ReservedSvIdentifiers.Contains(ids[i]))
                throw new InvalidDataException("Reserved SystemVerilog identifier.");
            offset += length;
        }
        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Length || offset >= input.Length)
            throw new InvalidDataException("Duplicate RAM identifier or missing collision mode.");
        HwReadDuringWrite collision = input[offset++] switch
        {
            0 => HwReadDuringWrite.OldData,
            1 => HwReadDuringWrite.NewData,
            2 => HwReadDuringWrite.NoChange,
            _ => throw new InvalidDataException("Unsupported read-during-write mode.")
        };
        var banks = BankedRamImageReaderV1.Read(input[offset..], token);
        token.ThrowIfCancellationRequested();
        return new(ids[0], ids[1], ids[2], ids[3], ids[4], ids[5], ids[6], collision, banks);
    }
}
