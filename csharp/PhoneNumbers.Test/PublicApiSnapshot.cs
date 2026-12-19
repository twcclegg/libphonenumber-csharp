using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using PublicApiGenerator;
using Xunit;

namespace PhoneNumbers.Test
{
    /// <summary>
    /// Compares an assembly's public surface with a snapshot checked in under the test project's
    /// <c>PublicApi/</c> directory, so that adding, changing or removing a public member shows up as a
    /// diff to that file in the pull request that does it. Package validation already fails the build
    /// on a breaking change, but it says nothing about an addition; this is what makes one visible.
    ///
    /// On a mismatch the current surface is written next to the approved file as
    /// <c>&lt;Assembly&gt;.&lt;tfm&gt;.received.txt</c> (git-ignored) and the test fails with the
    /// lines that differ. Accepting the change is moving the received file over the approved one.
    ///
    /// Shared by PhoneNumbers.Test and PhoneNumbers.Extensions.Test (linked, not copied). Each test
    /// project names its snapshot directory in an <see cref="AssemblyMetadataAttribute"/> keyed
    /// <c>PublicApiSnapshotDirectory</c>.
    /// </summary>
    internal static class PublicApiSnapshot
    {
        private const string DirectoryMetadataKey = "PublicApiSnapshotDirectory";
        private const int MaxDiffLines = 60;

        private static readonly ApiGeneratorOptions Options = new()
        {
            // net8.0 and net10.0 are compared against the same approved file, and package validation
            // already requires the targets to agree. What still tells the two builds apart is build
            // metadata rather than API: the framework the assembly was compiled for, and the
            // AssemblyMetadata the SDK stamps per target (IsAotCompatible appears on net10.0 only).
            ExcludeAttributes = new[]
            {
                typeof(TargetFrameworkAttribute).FullName!,
                typeof(AssemblyMetadataAttribute).FullName!,
            },
        };

        public static void AssertMatchesApproved(Assembly assembly)
        {
            var name = assembly.GetName().Name!;
            var directory = SnapshotDirectory();
            // Path.Join, not Path.Combine: the file names are never meant to replace the directory.
            var approvedPath = Path.Join(directory, name + ".approved.txt");
            var receivedPath = Path.Join(directory, name + "." + TargetFrameworkMoniker() + ".received.txt");

            var received = Normalize(assembly.GeneratePublicApi(Options));
            var approved = File.Exists(approvedPath) ? Normalize(File.ReadAllText(approvedPath)) : null;

            if (string.Equals(received, approved, StringComparison.Ordinal))
            {
                // Left behind by an earlier failing run; it no longer describes anything.
                File.Delete(receivedPath);
                return;
            }

            Directory.CreateDirectory(directory);
            File.WriteAllText(receivedPath, received);
            Assert.Fail(DescribeMismatch(name, approvedPath, receivedPath, approved, received));
        }

        private static string SnapshotDirectory()
        {
            var attribute = typeof(PublicApiSnapshot).Assembly
                .GetCustomAttributes<AssemblyMetadataAttribute>()
                .SingleOrDefault(a => a.Key == DirectoryMetadataKey);
            return Path.GetFullPath(attribute?.Value
                ?? throw new InvalidOperationException(
                    $"The test project must declare an AssemblyMetadata attribute named '{DirectoryMetadataKey}'."));
        }

        /// <summary>"net10.0" for the build of the test project that is running.</summary>
        private static string TargetFrameworkMoniker()
        {
            var attribute = typeof(PublicApiSnapshot).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()!;
            var version = new FrameworkName(attribute.FrameworkName).Version;
            return "net" + version.ToString(2);
        }

        /// <summary>
        /// LF line endings, no trailing whitespace and exactly one final newline, so the comparison
        /// survives a checkout with core.autocrlf and an editor that applies .editorconfig on save.
        /// </summary>
        private static string Normalize(string text)
        {
            var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(line => line.TrimEnd());
            return string.Join("\n", lines).TrimEnd('\n') + "\n";
        }

        /// <summary>
        /// The failure message. Internal so <c>TestPublicApiSnapshot</c> can check what it shows for
        /// changes that are easy to miss, such as indentation or line order.
        /// </summary>
        internal static string DescribeMismatch(
            string name, string approvedPath, string receivedPath, string? approved, string received)
        {
            var message = new StringBuilder();
            if (approved is null)
            {
                message.AppendLine("There is no approved public API snapshot for " + name + " at " + approvedPath + ".");
            }
            else
            {
                message.AppendLine("The public API of " + name + " no longer matches " + approvedPath + ".");
                message.AppendLine();
                AppendDiff(message, approvedPath, receivedPath, Lines(approved), Lines(received));
            }

            message.AppendLine();
            message.AppendLine("The current surface was written to " + receivedPath + ".");
            message.AppendLine("If the change is intended, move that file over the approved one and commit it with the change.");
            message.AppendLine("Adding or changing a public member of libphonenumber-csharp (csharp/PhoneNumbers) needs");
            message.AppendLine("explicit maintainer sign-off first - see AGENTS.md.");
            return message.ToString();
        }

        /// <summary>
        /// The lines only one side has, in order, indentation included. Not a real diff - a line that
        /// only moved, or a repeated line added or removed, is on both sides - but it names the members
        /// that changed, which is what someone reading a test failure needs. When no line is on one
        /// side only, it says so and points at <c>git diff --no-index</c> instead of listing nothing.
        /// </summary>
        private static void AppendDiff(
            StringBuilder message, string approvedPath, string receivedPath,
            IReadOnlyList<string> approved, IReadOnlyList<string> received)
        {
            var approvedSet = new HashSet<string>(approved, StringComparer.Ordinal);
            var receivedSet = new HashSet<string>(received, StringComparer.Ordinal);
            var changes = approved.Where(line => !receivedSet.Contains(line)).Select(line => "- " + line)
                .Concat(received.Where(line => !approvedSet.Contains(line)).Select(line => "+ " + line))
                .ToList();

            if (changes.Count == 0)
            {
                message.AppendLine("No line was added or removed: the snapshots differ only in line order, blank lines");
                message.AppendLine("or how often a line repeats. Compare the two files to see where:");
                message.AppendLine("  git diff --no-index \"" + approvedPath + "\" \"" + receivedPath + "\"");
                return;
            }

            foreach (var change in changes.Take(MaxDiffLines))
            {
                message.AppendLine(change);
            }

            if (changes.Count > MaxDiffLines)
            {
                message.Append("... and ").Append(changes.Count - MaxDiffLines).AppendLine(" more changed lines.");
            }
        }

        /// <summary>
        /// The non-blank lines of a normalized snapshot. Leading whitespace is kept: the comparison
        /// counts it, so the diff has to show it, or an indentation-only change fails with nothing listed.
        /// </summary>
        private static List<string> Lines(string text) =>
            text.Split('\n').Where(line => line.Length > 0).ToList();
    }
}
