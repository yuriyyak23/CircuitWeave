namespace LoopA
{
    public static class Accumulator
    {
        public static uint Weighted(uint input)
        {
            uint sum = 0;
            for (int i = 0; i < 16; i++)
                sum = unchecked(sum + input * (uint)(i + 1));
            return sum;
        }
        public static uint WrongOffset(uint input)
        {
            uint sum = 0;
            for (int i = 0; i < 16; i++)
                sum = unchecked(sum + input * (uint)(i + 2));
            return sum;
        }
        public static uint WrongOperation(uint input)
        {
            uint sum = 0;
            for (int i = 0; i < 16; i++)
                sum = unchecked(sum ^ input * (uint)(i + 1));
            return sum;
        }
        public static uint Checked(uint input)
        {
            uint sum = 0;
            for (int i = 0; i < 16; i++)
                sum = checked(sum + input * (uint)(i + 1));
            return sum;
        }
        public static uint TooMany(uint input)
        {
            uint sum = 0;
            for (int i = 0; i < 17; i++)
                sum = unchecked(sum + input * (uint)(i + 1));
            return sum;
        }
        public static uint RuntimeBound(uint input)
        {
            uint sum = 0;
            int count = 16;
            for (int i = 0; i < count; i++)
                sum = unchecked(sum + input * (uint)(i + 1));
            return sum;
        }
        private static uint state;
        private static uint ReadEffect(uint value) { state++; return value; }
        public static uint Effectful(uint input)
        {
            uint sum = 0;
            for (int i = 0; i < 16; i++)
                sum = unchecked(sum + ReadEffect(input) * (uint)(i + 1));
            return sum;
        }
    }
}
namespace LoopB
{
    public static class RenamedAccumulator
    {
        public static uint Evaluate(uint sample)
        {
            uint total = 0;
            for (int step = 0; step < 16; step++)
                total = unchecked(total + sample * (uint)(step + 1));
            return total;
        }
    }
}
