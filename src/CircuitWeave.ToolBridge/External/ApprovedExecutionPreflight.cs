using System.Security.Cryptography;

namespace CircuitWeave.ToolBridge.External;

/// <summary>
/// Re-checks the exact approved, frozen input and executable identities at the launch seam.
/// This is a refusal-only preflight, NOT a replacement for atomic fd-backed input mounts,
/// OS sandbox attestation, or descendant/CPU/memory/network containment.
/// </summary>
internal static class ApprovedExecutionPreflight
{
    public static async Task RevalidateAsync(ExternalPlannedAction plan, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsLinux())
            throw new ExternalToolRefusal("CW-EXT01-OS", "Approval preflight requires reviewed Linux APIs.");

        ToolInvocation invocation = plan.Invocation;
        if (invocation.ToolId != plan.Pin.Id ||
            invocation.Timeout != plan.Budget.WallTime ||
            invocation.MaxCapturedCharacters != plan.Budget.MaxCapturedCharacters ||
            invocation.Arguments is null || invocation.Environment is null ||
            plan.Inputs.IsDefaultOrEmpty)
            throw new ExternalToolRefusal("CW-EXT01-APPROVAL",
                "Frozen approved invocation is incomplete or inconsistent with its budget.");

        string expectedInvocation = ToolInvocationFingerprint.InvocationDigest(
            plan.Pin.Id, plan.Pin.ExecutablePath, plan.Pin.Sha256,
            invocation.Arguments, invocation.WorkingDirectory, invocation.Environment,
            invocation.Timeout, invocation.MaxCapturedCharacters);
        if (!string.Equals(expectedInvocation, plan.ExpectedRunnerInvocationDigest,
            StringComparison.Ordinal))
            throw new ExternalToolRefusal("CW-EXT01-APPROVAL",
                "Frozen invocation identity differs from the action approval.");

        string cwd = ExternalToolActionPlanner.RequireCanonicalDirectory(invocation.WorkingDirectory);
        foreach (ExternalInputIdentity input in plan.Inputs)
        {
            token.ThrowIfCancellationRequested();
            string path = Path.GetFullPath(Path.Combine(cwd, input.RelativePath));
            if (!ExternalToolActionPlanner.IsUnder(cwd, path))
                throw new ExternalToolRefusal("CW-EXT01-PATH", "Input left approved workspace.");
            ExternalToolActionPlanner.RequireNoLinks(cwd, path);
            try
            {
                await using FileStream stream = ExternalLinuxInputFile.OpenRegularRead(cwd, input.RelativePath, input.SizeBytes);
                string currentSha = Convert.ToHexString(
                    await SHA256.HashDataAsync(stream, token).ConfigureAwait(false))
                    .ToLowerInvariant();
                if (stream.Position != input.SizeBytes || stream.Length != input.SizeBytes ||
                    !string.Equals(currentSha, input.Sha256, StringComparison.Ordinal))
                    throw new ExternalToolRefusal("CW-EXT01-DRIFT",
                        "Approved source changed after planning.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new ExternalToolRefusal("CW-EXT01-INPUT",
                    "Approved source is no longer readable as a regular file.");
            }
            // Useful late mutation detection, not an atomic pin. No native execution is
            // authorized without a separately reviewed kernel isolation driver.
            ExternalToolActionPlanner.RequireNoLinks(cwd, path);
        }

        token.ThrowIfCancellationRequested();
        try
        {
            LinuxTrustedExecutablePolicy.RequireTrustedExecutable(plan.Pin.ExecutablePath);
            await using FileStream executable = new FileStream(plan.Pin.ExecutablePath,
                FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
            string actual = Convert.ToHexString(
                await SHA256.HashDataAsync(executable, token).ConfigureAwait(false))
                .ToLowerInvariant();
            if (!string.Equals(actual, plan.Pin.Sha256, StringComparison.Ordinal))
                throw new ExternalToolRefusal("CW-EXT01-PIN",
                    "Executable bytes differ from approved pin.");
            LinuxTrustedExecutablePolicy.RequireTrustedExecutable(plan.Pin.ExecutablePath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            ToolBridgeRefusalException)
        {
            throw new ExternalToolRefusal("CW-EXT01-PIN",
                "Approved executable is absent, untrusted or inaccessible.");
        }
    }
}
