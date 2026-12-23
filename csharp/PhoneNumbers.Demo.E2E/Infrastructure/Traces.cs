namespace PhoneNumbers.Demo.E2E.Infrastructure;

/// <summary>
/// One Playwright trace per failed test, in <c>artifacts/demo-e2e/traces/</c>. Open one with
/// <c>pwsh bin/Debug/net10.0/playwright.ps1 show-trace &lt;file&gt;</c>.
/// </summary>
internal static class Traces
{
    private static string Directory => Path.Combine(RepoPaths.Artifacts, "traces");

    /// <summary>Starts each run with an empty folder, so it only ever holds the latest run.</summary>
    public static void Reset()
    {
        if (System.IO.Directory.Exists(Directory))
            System.IO.Directory.Delete(Directory, recursive: true);
        System.IO.Directory.CreateDirectory(Directory);
    }

    public static string PathFor(string test)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = new string(test.Select(c => invalid.Contains(c) || c is '?' or '&' or '=' or '/' ? '_' : c).ToArray());
        return Path.Combine(Directory, name + ".zip");
    }
}
