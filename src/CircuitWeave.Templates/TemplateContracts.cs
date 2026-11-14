using CircuitWeave.Components;
using CircuitWeave.Contracts;

namespace CircuitWeave.Templates;

public interface IHardwareComponentTemplate
{
    string TemplateId { get; }
    HwComponent Instantiate(IReadOnlyDictionary<string,string> parameters);
}

public sealed record HardwareTemplateParameter(string Name, string Type,
    string? DefaultValue, bool Required);

public sealed class CounterTemplate : IHardwareComponentTemplate
{
    public string TemplateId => "portable.counter.v1";
    public HwComponent Instantiate(IReadOnlyDictionary<string,string> parameters) =>
        throw new NotImplementedException("Counter hardware composition and reset proofs not implemented.");
}

public sealed class FifoTemplate : IHardwareComponentTemplate
{
    public string TemplateId => "portable.fifo.v1";
    public HwComponent Instantiate(IReadOnlyDictionary<string,string> parameters) =>
        throw new NotImplementedException("FIFO ready/valid timing not implemented.");
}

public sealed class ArbiterTemplate : IHardwareComponentTemplate
{
    public string TemplateId => "portable.arbiter.v1";
    public HwComponent Instantiate(IReadOnlyDictionary<string,string> parameters) =>
        throw new NotImplementedException("Arbitration fairness and priority contracts not implemented.");
}

public sealed class RegisterBankTemplate : IHardwareComponentTemplate
{
    public string TemplateId => "portable.registerbank.v1";
    public HwComponent Instantiate(IReadOnlyDictionary<string,string> parameters) =>
        throw new NotImplementedException("Register bank port collisions and bypass not implemented.");
}
