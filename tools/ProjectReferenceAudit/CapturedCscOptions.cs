using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

internal static class CapturedCscOptions
{
    public static void ValidateAgainstProperties(System.Text.Json.JsonElement options, System.Text.Json.JsonElement properties)
    {
        var defines = options.GetProperty("defineConstants").EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
        var legacyDefines = (properties.GetProperty("DefineConstants").GetString() ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (!defines.SequenceEqual(legacyDefines, StringComparer.Ordinal) ||
            RequiredString(options, "langVersion") != properties.GetProperty("LangVersion").GetString() ||
            RequiredString(options, "nullable") != properties.GetProperty("Nullable").GetString())
            throw new InvalidDataException("Captured Csc options disagree with legacy project properties.");
    }

    public static CSharpParseOptions CreateParseOptions(System.Text.Json.JsonElement options)
    {
        var languageText = RequiredString(options, "langVersion");
        if (!LanguageVersionFacts.TryParse(languageText, out var language))
            throw new InvalidDataException("Unsupported captured Csc LangVersion: " + languageText);
        var symbols = options.GetProperty("defineConstants").EnumerateArray()
            .Select(x => x.GetString() ?? throw new InvalidDataException("Null Csc define symbol."));
        return new CSharpParseOptions(language, preprocessorSymbols: symbols);
    }

    public static CSharpParseOptions CreateLegacyParseOptions(System.Text.Json.JsonElement properties)
    {
        var languageText = properties.GetProperty("LangVersion").GetString();
        if (!LanguageVersionFacts.TryParse(languageText, out var language))
            throw new InvalidDataException("Unsupported legacy language version.");
        var defines = (properties.GetProperty("DefineConstants").GetString() ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new CSharpParseOptions(language, preprocessorSymbols: defines);
    }

    public static CSharpCompilationOptions CreateCompilationOptions(System.Text.Json.JsonElement options)
    {
        var outputKind = RequiredString(options, "targetType") switch
        {
            "Library" => OutputKind.DynamicallyLinkedLibrary,
            "Exe" => OutputKind.ConsoleApplication,
            "WinExe" => OutputKind.WindowsApplication,
            "Module" => OutputKind.NetModule,
            var value => throw new InvalidDataException("Unsupported captured Csc TargetType: " + value),
        };

        var nullable = RequiredString(options, "nullable") switch
        {
            "enable" => NullableContextOptions.Enable,
            "disable" => NullableContextOptions.Disable,
            "warnings" => NullableContextOptions.Warnings,
            "annotations" => NullableContextOptions.Annotations,
            var value => throw new InvalidDataException("Unsupported captured Csc Nullable mode: " + value),
        };

        var diagnostics = ImmutableDictionary.CreateBuilder<string, ReportDiagnostic>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in options.GetProperty("warningsAsErrors").EnumerateArray())
            AddSpecificDiagnostic(diagnostics, id.GetString(), ReportDiagnostic.Error);
        foreach (var id in options.GetProperty("disabledWarnings").EnumerateArray())
            AddSpecificDiagnostic(diagnostics, id.GetString(), ReportDiagnostic.Suppress);

        var result = new CSharpCompilationOptions(outputKind,
                optimizationLevel: ReadBoolean(options, "optimize") ? OptimizationLevel.Release : OptimizationLevel.Debug,
                checkOverflow: ReadBoolean(options, "checkOverflowUnderflow"),
                allowUnsafe: ReadBoolean(options, "allowUnsafeBlocks"),
                generalDiagnosticOption: ReadBoolean(options, "treatWarningsAsErrors") ? ReportDiagnostic.Error : ReportDiagnostic.Default,
                nullableContextOptions: nullable)
            .WithWarningLevel(ReadInt32(options, "warningLevel"))
            .WithSpecificDiagnosticOptions(diagnostics.ToImmutable());
        return result;
    }

    public static CSharpCompilationOptions CreateLegacyCompilationOptions(System.Text.Json.JsonElement properties)
    {
        var nullable = properties.GetProperty("Nullable").GetString() == "enable"
            ? NullableContextOptions.Enable
            : NullableContextOptions.Disable;
        return new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: nullable);
    }

    public static void SelfTest()
    {
        using var document = System.Text.Json.JsonDocument.Parse("""
        {
          "targetType":"Library", "optimize":true, "checkOverflowUnderflow":false,
          "allowUnsafeBlocks":false, "treatWarningsAsErrors":false,
          "warningsAsErrors":["CS0168","NU1605"], "disabledWarnings":["1701","1702"],
          "warningLevel":11, "nullable":"enable", "langVersion":"15.0",
          "defineConstants":["TRACE","DEBUG","TESTING"]
        }
        """);
        var options = document.RootElement;
        var parse = CreateParseOptions(options);
        var compilation = CreateCompilationOptions(options);
        if (!LanguageVersionFacts.TryParse("15.0", out var expectedLanguage) ||
            parse.LanguageVersion != expectedLanguage ||
            !parse.PreprocessorSymbolNames.ToHashSet(StringComparer.Ordinal).SetEquals(["TRACE", "DEBUG", "TESTING"]) ||
            compilation.OutputKind != OutputKind.DynamicallyLinkedLibrary ||
            compilation.OptimizationLevel != OptimizationLevel.Release ||
            compilation.CheckOverflow || compilation.AllowUnsafe || compilation.WarningLevel != 11 ||
            compilation.NullableContextOptions != NullableContextOptions.Enable ||
            compilation.SpecificDiagnosticOptions["CS0168"] != ReportDiagnostic.Error ||
            compilation.SpecificDiagnosticOptions["1701"] != ReportDiagnostic.Suppress)
            throw new InvalidOperationException("Captured Csc option mapping fixture failed.");

        using var unsupported = System.Text.Json.JsonDocument.Parse("""
        { "targetType":"WinMDObj", "optimize":false, "checkOverflowUnderflow":false,
          "allowUnsafeBlocks":false, "treatWarningsAsErrors":false, "warningsAsErrors":[],
          "disabledWarnings":[], "warningLevel":4, "nullable":"enable", "langVersion":"15.0",
          "defineConstants":[] }
        """);
        try
        {
            _ = CreateCompilationOptions(unsupported.RootElement);
            throw new InvalidOperationException("Unsupported target type was accepted.");
        }
        catch (InvalidDataException)
        {
        }
        Console.WriteLine("Captured Csc option mapping and fail-closed target fixture passed.");
    }

    private static string RequiredString(System.Text.Json.JsonElement options, string property) =>
        options.GetProperty(property).GetString() ?? throw new InvalidDataException("Null Csc option: " + property);

    private static bool ReadBoolean(System.Text.Json.JsonElement options, string property) =>
        options.GetProperty(property).GetBoolean();

    private static int ReadInt32(System.Text.Json.JsonElement options, string property) =>
        options.GetProperty(property).GetInt32();

    private static void AddSpecificDiagnostic(ImmutableDictionary<string, ReportDiagnostic>.Builder options, string? id, ReportDiagnostic value)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new InvalidDataException("Empty captured warning ID.");
        if (options.TryGetValue(id, out var previous) && previous != value)
            throw new InvalidDataException("Captured warning ID is both suppressed and promoted: " + id);
        options[id] = value;
    }
}
