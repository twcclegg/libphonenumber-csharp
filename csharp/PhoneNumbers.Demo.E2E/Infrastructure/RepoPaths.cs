namespace PhoneNumbers.Demo.E2E.Infrastructure;

internal static class RepoPaths
{
    /// <summary>The repository root: the nearest folder above the test binaries holding global.json.</summary>
    public static string Root { get; } = FindRoot();

    /// <summary>Where traces and the local publish go: git-ignored, and uploaded by CI on failure.</summary>
    public static string Artifacts => Path.Combine(Root, "artifacts", "demo-e2e");

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "global.json")))
                return dir.FullName;
        }

        throw new InvalidOperationException($"No global.json above {AppContext.BaseDirectory}.");
    }
}
