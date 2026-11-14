namespace CircuitWeave.Contracts;

/// <summary>Attributes communicate hardware intent only. No attribute grants admissibility or equivalence.</summary>
public interface IHardwareIntentAttribute { }

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class HwModuleAttribute(string name) : Attribute, IHardwareIntentAttribute
{
    public string Name { get; } = name;
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HwImportMethodAttribute(
    Type declaringType, string method, params Type[] parameterTypes) : Attribute, IHardwareIntentAttribute
{
    public Type DeclaringType { get; } = declaringType;
    public string Method { get; } = method;
    public IReadOnlyList<Type> ParameterTypes { get; } = parameterTypes;
}

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class HwCombinationalAttribute : Attribute, IHardwareIntentAttribute { }

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class HwClockedAttribute(string clockName) : Attribute, IHardwareIntentAttribute
{
    public string ClockName { get; } = clockName;
}

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class HwRegisterAttribute(int width) : Attribute, IHardwareIntentAttribute
{
    public int Width { get; } = width;
}

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class HwMemoryAttribute(int depth, int wordWidth) : Attribute, IHardwareIntentAttribute
{
    public int Depth { get; } = depth;
    public int WordWidth { get; } = wordWidth;
}

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class HwWidthAttribute(int bits) : Attribute, IHardwareIntentAttribute
{
    public int Bits { get; } = bits;
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class HwLatencyAttribute(int cycles) : Attribute, IHardwareIntentAttribute
{
    public int Cycles { get; } = cycles;
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class HwPipelineAttribute(int initiationInterval) : Attribute, IHardwareIntentAttribute
{
    public int InitiationInterval { get; } = initiationInterval;
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class HwClockDomainAttribute(string name) : Attribute, IHardwareIntentAttribute
{
    public string Name { get; } = name;
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Field)]
public sealed class HwResetAttribute(string signal, bool activeLow = false) : Attribute, IHardwareIntentAttribute
{
    public string Signal { get; } = signal;
    public bool ActiveLow { get; } = activeLow;
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Field)]
public sealed class HwIgnoreAttribute(string reason) : Attribute, IHardwareIntentAttribute
{
    public string Reason { get; } = reason;
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HwUseIpAttribute(string semanticId) : Attribute, IHardwareIntentAttribute
{
    public string SemanticId { get; } = semanticId;
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Field, AllowMultiple = true)]
public sealed class HwStateBindingAttribute(string goldenField, int width) : Attribute, IHardwareIntentAttribute
{
    public string GoldenField { get; } = goldenField;
    public int Width { get; } = width;
}

[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class HwParameterAttribute(string name, int value) : Attribute, IHardwareIntentAttribute
{
    public string Name { get; } = name;
    public int Value { get; } = value;
}
