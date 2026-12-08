/// <summary>Startup-hook entry type required by the .NET runtime.</summary>
public static class StartupHook
{
    /// <summary>Called by the .NET startup-hook loader before the target managed entry point.</summary>
    public static void Initialize() =>
        global::CircuitWeave.CscAssemblyLoadStartupHookV1.Observer.TryStart();
}
