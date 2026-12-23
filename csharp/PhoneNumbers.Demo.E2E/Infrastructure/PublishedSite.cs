using System.Diagnostics;

namespace PhoneNumbers.Demo.E2E.Infrastructure;

/// <summary>Finds (or, locally, produces) the published demo's <c>wwwroot</c>.</summary>
internal static class PublishedSite
{
    public static async Task<string> LocateAsync()
    {
        var dir = Environment.GetEnvironmentVariable("DEMO_SITE_DIR");
        if (string.IsNullOrWhiteSpace(dir))
            dir = await PublishAsync();

        var wwwroot = Directory.Exists(Path.Combine(dir, "wwwroot")) ? Path.Combine(dir, "wwwroot") : dir;
        var index = Path.Combine(wwwroot, "index.html");
        if (!File.Exists(index))
            throw new InvalidOperationException($"No index.html in {wwwroot}: is DEMO_SITE_DIR the demo's publish output?");

        // Mirrors "Configure for GitHub Pages" in .github/workflows/deploy-demo.yml. Pages answers
        // any unknown path with 404.html, and that copy of the app is how a deep link boots.
        File.Copy(index, Path.Combine(wwwroot, "404.html"), overwrite: true);
        return wwwroot;
    }

    /// <summary>
    /// Local convenience: the same publish the deploy workflow runs, once per test run, into the
    /// git-ignored <c>artifacts/</c> folder. CI publishes in its own step and sets DEMO_SITE_DIR.
    /// </summary>
    private static async Task<string> PublishAsync()
    {
        var output = Path.Combine(RepoPaths.Root, "artifacts", "demo-e2e", "site");
        var project = Path.Combine(RepoPaths.Root, "csharp", "PhoneNumbers.Demo", "PhoneNumbers.Demo.csproj");
        // Always into an empty folder, as the deploy does: UpdateBaseHref in the demo's csproj
        // rewrites <base href="/" /> in place, so publishing over an earlier output (whose
        // index.html is not copied again) fails to find the tag to replace.
        if (Directory.Exists(output))
            Directory.Delete(output, recursive: true);

        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = RepoPaths.Root,
        };
        foreach (var arg in new[] { "publish", project, "-c", "Release", "-o", output, $"-p:PathBase={SiteFixture.PathBase}", "--nologo" })
            start.ArgumentList.Add(arg);
        // `dotnet test` exports MSBuild variables pointing at its own build; a child build must
        // resolve its SDK afresh.
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase)).ToList())
            start.Environment.Remove(key);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start dotnet publish.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"dotnet publish of the demo failed ({process.ExitCode}):\n{await stdout}\n{await stderr}");

        return output;
    }
}
