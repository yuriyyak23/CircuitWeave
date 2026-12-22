using System.Reflection;
using System.Text.Json;
using CircuitWeave.Cli;
using CircuitWeave.Contracts;
using CircuitWeave.Orchestration;
using System.Security.Cryptography;

internal static class RunPolicyPreflightChecks
{
    public static async Task Run()
    {
        MethodInfo preflight = typeof(CSharpHlsCompileService).GetMethod("PreflightRunPolicyV2",
            BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Typed run-policy preflight helper is unavailable.");

        CSharpHlsCompileResponse? Assess(CSharpHlsRunPolicyRequest? request,
            IReadOnlyDictionary<string, string>? options = null) =>
            (CSharpHlsCompileResponse?)preflight.Invoke(null,
                [request, options ?? new Dictionary<string, string>(StringComparer.Ordinal)]);

        void Expect(CSharpHlsRunPolicyRequest? request, CSharpHlsPolicyRefusal refusal,
            IReadOnlyDictionary<string, string>? options = null)
        {
            CSharpHlsCompileResponse response = Assess(request, options)
                ?? throw new InvalidOperationException("Policy request unexpectedly bypassed preflight.");
            if (response.Outcome != CompilerOutcome.Refused ||
                response.RunPolicyAssessment is not { Applied: null } assessment || assessment.Refusal != refusal)
                throw new InvalidOperationException($"Expected {refusal}; got {response.RunPolicyAssessment?.Refusal}.");
            using JsonDocument payload = JsonDocument.Parse(response.Payload
                ?? throw new InvalidOperationException("Policy refusal omitted its payload."));
            JsonElement root = payload.RootElement;
            if (root.GetProperty("status").GetString() != "Refused" ||
                root.GetProperty("code").GetString() != "CWHLS2010" ||
                root.GetProperty("appliedMode").ValueKind != JsonValueKind.Null ||
                root.GetProperty("appliedProfile").ValueKind != JsonValueKind.Null ||
                root.GetProperty("authority").GetString() != "None" ||
                root.GetProperty("compilation").GetString() != "NotRun" ||
                root.GetProperty("publication").GetString() != "NotRun" ||
                root.GetProperty("verification").GetString() != "NotRun")
                throw new InvalidOperationException("Policy preflight refusal lost fail-closed stage/result fields.");
        }

        if (Assess(null) is not null)
            throw new InvalidOperationException("No-policy request changed the legacy service route.");

        Expect(new(CSharpHlsRunMode.Engineering), CSharpHlsPolicyRefusal.AppliedRunAuthorityUnavailable);
        Expect(new(CSharpHlsRunMode.Qualification, CSharpHlsEvidenceProfile.ExtendedLocal),
            CSharpHlsPolicyRefusal.AppliedRunAuthorityUnavailable);
        Expect(new(CSharpHlsRunMode.Engineering, CSharpHlsEvidenceProfile.StrictIndependent),
            CSharpHlsPolicyRefusal.PolicyProviderUnavailable);
        Expect(new(CSharpHlsRunMode.Qualification, ProviderIds: ["trusted-provider"]),
            CSharpHlsPolicyRefusal.PolicyProviderUnavailable);
        Expect(new(CSharpHlsRunMode.Qualification, RequirementsVersion: "2"),
            CSharpHlsPolicyRefusal.UnsupportedPolicyRequirements);
        Expect(new((CSharpHlsRunMode)99), CSharpHlsPolicyRefusal.InvalidPolicyRequest);
        Expect(new(CSharpHlsRunMode.Prototype, CSharpHlsEvidenceProfile.StrictIndependent),
            CSharpHlsPolicyRefusal.InvalidPolicyRequest);
        Expect(new(CSharpHlsRunMode.Engineering, ProviderIds: ["same", "same"]),
            CSharpHlsPolicyRefusal.InvalidPolicyRequest);
        Expect(new(CSharpHlsRunMode.Engineering, ProviderIds: ["bad/id"]),
            CSharpHlsPolicyRefusal.InvalidPolicyRequest);
        Expect(new(CSharpHlsRunMode.Engineering), CSharpHlsPolicyRefusal.InvalidPolicyRequest,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["--run-policy-format"] = "applied-run/v2"
            });

        var cliRequest = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["--run-policy-format"] = "applied-run/v2",
            ["--validation-mode"] = "Engineering",
            ["--evidence-profile"] = "Standard"
        };
        Expect(null, CSharpHlsPolicyRefusal.AppliedRunAuthorityUnavailable, cliRequest);
        cliRequest["--evidence-profile"] = "StrictIndependent";
        Expect(null, CSharpHlsPolicyRefusal.PolicyProviderUnavailable, cliRequest);
        cliRequest["--validation-mode"] = "Unknown";
        Expect(null, CSharpHlsPolicyRefusal.InvalidPolicyRequest, cliRequest);

        string cliRoot = Directory.CreateTempSubdirectory("cw-rp31-p-cli-").FullName;
        try
        {
            string missingRequest = Path.Combine(cliRoot, "must-not-be-read.json");
            string missingWorkspace = Path.Combine(cliRoot, "must-not-be-created");
            string requestPin = Convert.ToHexStringLower(SHA256.HashData("synthetic request pin"u8));
            async Task<(int ExitCode, string Error)> RunCli(params string[] policyOptions)
            {
                TextWriter priorError = Console.Error;
                using StringWriter capture = new();
                Console.SetError(capture);
                try
                {
                    int exitCode = await CSharpHlsProduceCommand.RunAsync([
                        "csharp-hls", "produce", "--request", missingRequest,
                        "--request-sha256", requestPin, "--workspace", missingWorkspace,
                        .. policyOptions]);
                    return (exitCode, capture.ToString());
                }
                finally { Console.SetError(priorError); }
            }

            async Task VerifyCli(CSharpHlsPolicyRefusal refusal, params string[] policyOptions)
            {
                (int exitCode, string error) = await RunCli(policyOptions);
                using JsonDocument payload = JsonDocument.Parse(error);
                if (exitCode != 2 || payload.RootElement.GetProperty("reasonCode").GetString() != refusal.ToString() ||
                    payload.RootElement.GetProperty("authority").GetString() != "None" ||
                    payload.RootElement.GetProperty("compilation").GetString() != "NotRun" ||
                    payload.RootElement.GetProperty("publication").GetString() != "NotRun" ||
                    payload.RootElement.GetProperty("verification").GetString() != "NotRun" ||
                    File.Exists(missingRequest) || Directory.Exists(missingWorkspace))
                    throw new InvalidOperationException($"CLI preflight did not fail before request/workspace use: expected {refusal}.");
            }

            await VerifyCli(CSharpHlsPolicyRefusal.AppliedRunAuthorityUnavailable,
                "--run-policy-format", "applied-run/v2", "--validation-mode", "Engineering");
            await VerifyCli(CSharpHlsPolicyRefusal.PolicyProviderUnavailable,
                "--run-policy-format", "applied-run/v2", "--validation-mode", "Engineering",
                "--evidence-profile", "StrictIndependent");
            await VerifyCli(CSharpHlsPolicyRefusal.InvalidPolicyRequest,
                "--run-policy-format", "applied-run/v2", "--validation-mode", "Unknown");
            await VerifyCli(CSharpHlsPolicyRefusal.InvalidPolicyRequest,
                "--run-policy-format", "applied-run/v2", "--validation-mode", "Engineering",
                "--evidence-profile", "Standard", "--evidence-profile", "ExtendedLocal");
        }
        finally { Directory.Delete(cliRoot, recursive: true); }

        Console.WriteLine("RP31-P typed SDK and CLI preflight/refusal matrix PASS; exit=2; request/workspace untouched; applied=null; stages=NotRun");
    }
}
