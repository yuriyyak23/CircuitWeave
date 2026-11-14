# Declarative component example (pseudocode)

```csharp
public sealed class AluCluster : HwComponent
{
    public override HwModule Describe(IHardwareBuildContext context)
        => Hw.Module("alu_cluster", m =>
        {
            // Four ALU-class lanes are one possible microarchitectural composition,
            // not evidence for full CPU correctness.
            var lane0 = m.Instance<ScalarAddWordImportedComponent>("lane0");
            // Declare typed ports, connect all signals, validate drivers.
            // The builder currently throws NotImplementedException.
        });
}
```

Golden operation import (from externally pinned manifest) and structural elaboration are parallel authoring modes; both must converge on typed HWIR before any backend. Under no circumstances should Describe be called on every CPU tick.
