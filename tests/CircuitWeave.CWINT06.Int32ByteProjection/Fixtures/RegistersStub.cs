namespace emu8080.Core
{
    public sealed class Registers
    {
        public Flags Flags { get; } = new();
    }

    public sealed class Flags
    {
        public void CalcZeroFlag(byte value) { }
        public void CalcZeroFlag(ushort value) { }
        public void CalcSignFlag(byte value) { }
        public void CalcSignFlag(ushort value) { }
        public void CalcParityFlag(byte value) { }
        public void CalcAuxCarryFlag(byte value, byte mask) { }
    }
}
