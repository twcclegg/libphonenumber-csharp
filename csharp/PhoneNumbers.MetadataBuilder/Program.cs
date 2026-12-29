/*
 * Copyright (C) 2026 The Libphonenumber Authors
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace PhoneNumbers.MetadataBuilder;

/// <summary>
/// Build-time tool that converts the XML metadata files in <c>resources/</c> into per-region
/// binary files consumed at runtime. Mirrors the Java upstream's
/// <c>BuildMetadataProtoFromXml</c>: one file per region (or per country-calling-code for
/// non-geographical entities and alternate formats), serialized via
/// <see cref="BuildMetadataFromBin"/>.
/// </summary>
internal static class Program
{
    private const string PhoneMetadataPrefix = "PhoneNumberMetadata";
    private const string ShortMetadataPrefix = "ShortNumberMetadata";
    private const string AlternateFormatsPrefix = "PhoneNumberAlternateFormats";
    private const string TestMetadataPrefix = "PhoneNumberMetadataForTesting";

    private const string NonGeoEntityRegionCode = "001";

    public static int Main(string[] args)
    {
        try
        {
            // Serialize concurrent invocations across MSBuild parents (PhoneNumbers and
            // PhoneNumbers.Test both call us during a parallel `dotnet build` of the sln). Without
            // this, two processes can race writing the same file under obj/geocoding/ — the
            // failure mode that broke CI in the previous attempt at this PR. Mutex name keys off
            // the output dir so different output trees don't cross-block, but a single writer
            // owns each tree at a time.
            var mutexName = ComputeMutexName(args);
            using var mutex = new Mutex(initiallyOwned: false, name: mutexName);
            // Mutex.WaitOne returns true once acquired; an abandoned mutex (the prior process died
            // while holding it) throws AbandonedMutexException, but is ours all the same. What the
            // dead process left behind is then up to the subcommand. geocoding and carrier redo an
            // interrupted run. The others write their bins in place and compare timestamps only, so
            // they can take a bin that was cut short for an up-to-date one; deleting the output
            // directory is the way out of that.
            try { mutex.WaitOne(); }
            catch (AbandonedMutexException) { /* acquired nevertheless; see above. */ }

            try { return Run(args); }
            finally { mutex.ReleaseMutex(); }
        }
        // Deliberately broad: this is the process-wide handler for a build-time tool, and the
        // work it guards reaches XML parsing, file I/O and named-mutex code that between them
        // can throw a dozen unrelated types. Nothing is swallowed — the full exception goes to
        // stderr and the non-zero exit code fails the MSBuild target that invoked us — so
        // narrowing this would only trade a readable one-line diagnostic for an unhandled-
        // exception crash dump, with no change to whether the build fails.
        catch (Exception ex)
        {
            Console.Error.WriteLine($"PhoneNumbers.MetadataBuilder failed: {ex.Message}");
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    /// <summary>
    /// Builds a stable, OS-friendly mutex name from the output path so concurrent invocations
    /// targeting the SAME output dir contend, but invocations targeting different dirs (e.g.
    /// PhoneNumbers/obj/geocoding vs PhoneNumbers.Test/obj/test-geocoding) run in parallel.
    /// Hashed to dodge the named-mutex character restrictions (no path separators on Windows;
    /// 250-char limit on macOS/Linux IIRC).
    /// </summary>
    private static string ComputeMutexName(string[] args)
    {
        // args[2] is the output dir/file for every supported subcommand.
        var key = args.Length >= 3 ? Path.GetFullPath(args[2]) : "global";
        using var sha = SHA1.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
        return "Global\\PhoneNumbers.MetadataBuilder." + Convert.ToHexString(hash);
    }

    private static int Run(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine(
                "Usage: PhoneNumbers.MetadataBuilder <kind> <input> <output-dir-or-file>");
            Console.Error.WriteLine(
                "  kind: phone | short | alternate | test         (XML metadata file -> per-region bins)");
            Console.Error.WriteLine(
                "        geocoding | carrier                      (<type>/ tree -> per-(lang,cc) bins)");
            Console.Error.WriteLine(
                "        timezones                                (timezones/map_data.txt -> single bin)");
            Console.Error.WriteLine(
                "        locale                                   (locale/country_names.txt -> per-country bins)");
            return 2;
        }

        var kind = args[0];
        var input = args[1];
        var output = args[2];

        return kind switch
        {
            "phone" => BuildPerRegion(input, output, PhoneMetadataPrefix,
                isShortNumberMetadata: false, isAlternateFormatsMetadata: false),
            "short" => BuildPerRegion(input, output, ShortMetadataPrefix,
                isShortNumberMetadata: true, isAlternateFormatsMetadata: false),
            "alternate" => BuildPerRegion(input, output, AlternateFormatsPrefix,
                isShortNumberMetadata: false, isAlternateFormatsMetadata: true),
            "test" => BuildPerRegion(input, output, TestMetadataPrefix,
                isShortNumberMetadata: false, isAlternateFormatsMetadata: false),
            "geocoding" => BuildGeocoding(input, output),
            "carrier" => BuildGeocoding(input, output),
            "timezones" => BuildTimezones(input, output),
            "locale" => BuildLocaleNames(input, output),
            _ => UnknownKind(kind),
        };
    }

    /// <summary>
    /// Walks an input directory tree shaped <c>&lt;inputDir&gt;/&lt;lang&gt;/&lt;countryCode&gt;.txt</c>
    /// (the layout used by libphonenumber's geocoding/ and carrier/ trees) and emits one binary
    /// file per (lang, countryCode) pair as <c>&lt;outputDir&gt;/&lt;lang&gt;.&lt;countryCode&gt;</c>.
    /// </summary>
    /// <remarks>
    /// Being killed at any point must not leave a set of bins that a later build embeds as it is.
    /// Bins are therefore written elsewhere and moved into place whole, and
    /// <see cref="GeocodingGateBin"/> comes last, after the rest of the directory is right.
    /// </remarks>
    private static int BuildGeocoding(string inputDir, string outputDir)
    {
        if (!Directory.Exists(inputDir))
            throw new DirectoryNotFoundException($"Input directory not found: {inputDir}");
        var inputs = FindGeocodingInputs(inputDir);
        if (IsGeocodingOutputUpToDate(inputs, outputDir))
            return 0;

        // Next to the output directory, not in it: everything in that one gets embedded. A previous
        // run that was killed may have left files here.
        var stagingDir = Path.TrimEndingDirectorySeparator(outputDir) + ".tmp";
        if (Directory.Exists(stagingDir))
            Directory.Delete(stagingDir, recursive: true);
        Directory.CreateDirectory(stagingDir);
        foreach (var input in inputs)
        {
            var map = ParseAreaCodeText(input.Value);
            using var gz = new GZipStream(File.Create(Path.Join(stagingDir, input.Key)), CompressionLevel.SmallestSize);
            BuildPrefixMapFromBin.WriteAreaCodeMap(gz, map);
        }

        Directory.CreateDirectory(outputDir);
        foreach (var name in inputs.Keys.Where(name => name != GeocodingGateBin))
            MoveIntoPlace(name);
        // Bins whose .txt is gone. A deleted .txt does not make MSBuild run this tool, so they go the
        // next time something else does: a changed or added .txt, or a new build of the tool.
        foreach (var file in Directory.GetFiles(outputDir).Where(file => !inputs.ContainsKey(Path.GetFileName(file))))
            File.Delete(file);
        if (inputs.ContainsKey(GeocodingGateBin))
            MoveIntoPlace(GeocodingGateBin);
        Directory.Delete(stagingDir, recursive: true);

        Console.Out.WriteLine($"PhoneNumbers.MetadataBuilder: wrote {inputs.Count} geocoding bin file(s) to {outputDir}");
        return 0;

        void MoveIntoPlace(string name) =>
            File.Move(Path.Join(stagingDir, name), Path.Join(outputDir, name), overwrite: true);
    }

    /// <summary>
    /// The bin the MSBuild targets that run geocoding and carrier name as their output. While it is
    /// missing or old MSBuild runs the tool again, and once it is new it doesn't.
    /// </summary>
    private const string GeocodingGateBin = "en.1";

    /// <summary>Returns the .txt files by the name of the bin each one becomes.</summary>
    private static SortedDictionary<string, string> FindGeocodingInputs(string inputDir)
    {
        var inputs = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var langDir in Directory.EnumerateDirectories(inputDir))
        {
            foreach (var txtPath in Directory.EnumerateFiles(langDir, "*.txt"))
                inputs.Add($"{Path.GetFileName(langDir)}.{Path.GetFileNameWithoutExtension(txtPath)}", txtPath);
        }
        return inputs;
    }

    /// <summary>
    /// Converts <c>resources/timezones/map_data.txt</c> into a single binary file at the supplied
    /// output path. The text format pairs a phone-number prefix with one or more IANA tz names
    /// joined by '&amp;'; we split here and store the array directly so the runtime mapper doesn't
    /// have to.
    /// </summary>
    private static int BuildTimezones(string inputFile, string outputFile)
    {
        if (!File.Exists(inputFile))
            throw new FileNotFoundException($"Input file not found: {inputFile}", inputFile);
        if (File.Exists(outputFile)
            && File.GetLastWriteTimeUtc(outputFile) >= File.GetLastWriteTimeUtc(inputFile))
            return 0;
        Directory.CreateDirectory(Path.GetDirectoryName(outputFile)!);

        var map = ParseTimezoneText(inputFile, splitter: '&');
        using var gz = new GZipStream(File.Create(outputFile), CompressionLevel.SmallestSize);
        BuildPrefixMapFromBin.WriteTimezoneMap(gz, map);
        Console.Out.WriteLine($"PhoneNumbers.MetadataBuilder: wrote {map.Count} timezone entries to {outputFile}");
        return 0;
    }

    /// <summary>
    /// Converts <c>resources/locale/country_names.txt</c> (lines of
    /// <c>country|language|name</c>) into one binary file per country, named for the country so
    /// the runtime can load a single country's names on demand instead of every country's.
    /// </summary>
    private static int BuildLocaleNames(string inputFile, string outputDir)
    {
        if (!File.Exists(inputFile))
            throw new FileNotFoundException($"Input file not found: {inputFile}", inputFile);
        if (IsLocaleOutputUpToDate(inputFile, outputDir))
            return 0;
        Directory.CreateDirectory(outputDir);

        var byCountry = ParseLocaleText(inputFile);
        foreach (var country in byCountry)
        {
            var outPath = Path.Join(outputDir, Path.GetFileName(country.Key));
            using var gz = new GZipStream(File.Create(outPath), CompressionLevel.SmallestSize);
            BuildPrefixMapFromBin.WriteLocaleNames(gz, country.Value);
        }
        Console.Out.WriteLine(
            $"PhoneNumbers.MetadataBuilder: wrote {byCountry.Count} locale bin file(s) to {outputDir}");
        return 0;
    }

    private static SortedDictionary<string, SortedDictionary<string, string>> ParseLocaleText(string path)
    {
        var byCountry = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
        using var reader = new StreamReader(path, Encoding.UTF8);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            line = line.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var first = line.IndexOf('|');
            if (first < 0) continue;
            var second = line.IndexOf('|', first + 1);
            if (second < 0) continue;

            var country = line.Substring(0, first);
            var language = line.Substring(first + 1, second - first - 1);
            // Names never contain '|' (asserted when this file was first generated), so the
            // remainder of the line is the name even though it is free text.
            var name = line.Substring(second + 1);

            if (!byCountry.TryGetValue(country, out var names))
                byCountry[country] = names = new SortedDictionary<string, string>(StringComparer.Ordinal);
            names[language] = name;
        }
        return byCountry;
    }

    /// <summary>
    /// Returns true when the per-country locale bins are all at least as new as the text they are
    /// generated from. Same short-circuit as the other kinds, for the same reason.
    /// </summary>
    private static bool IsLocaleOutputUpToDate(string inputFile, string outputDir)
    {
        if (!Directory.Exists(outputDir)) return false;
        var existing = Directory.GetFiles(outputDir);
        if (existing.Length == 0) return false;
        var inputMTime = File.GetLastWriteTimeUtc(inputFile);
        if (existing.Any(file => File.GetLastWriteTimeUtc(file) < inputMTime)) return false;
        return true;
    }

    /// <summary>
    /// Returns true when every per-region bin under <paramref name="outputDir"/> matching the
    /// supplied prefix is at least as new as <paramref name="inputXml"/>. Used inside the mutex
    /// to short-circuit redundant work when a sibling MSBuild inner build already generated the
    /// bins.
    /// </summary>
    private static bool IsOutputUpToDate(string inputXml, string outputDir, string filePrefix)
    {
        if (!Directory.Exists(outputDir)) return false;
        var existing = Directory.GetFiles(outputDir, filePrefix + "_*");
        if (existing.Length == 0) return false;
        var inputMTime = File.GetLastWriteTimeUtc(inputXml);
        return !existing.Any(file => File.GetLastWriteTimeUtc(file) < inputMTime);
    }

    /// <summary>
    /// Geocoding analog: <paramref name="outputDir"/> must hold a bin for each of the
    /// <paramref name="inputs"/> and nothing else, all at least as new as the newest input and as
    /// this tool, whose newer build may write a newer format.
    /// </summary>
    private static bool IsGeocodingOutputUpToDate(SortedDictionary<string, string> inputs, string outputDir)
    {
        if (!Directory.Exists(outputDir)) return false;
        var existing = Directory.GetFiles(outputDir);
        if (existing.Length != inputs.Count || !existing.All(file => inputs.ContainsKey(Path.GetFileName(file))))
            return false;
        var newestInput = inputs.Values.Append(typeof(Program).Assembly.Location)
            .Select(File.GetLastWriteTimeUtc).Max();
        return !existing.Any(file => File.GetLastWriteTimeUtc(file) < newestInput);
    }

    private static SortedDictionary<int, string> ParseAreaCodeText(string path)
    {
        var map = new SortedDictionary<int, string>();
        using var reader = new StreamReader(path, Encoding.UTF8);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            line = line.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var pipe = line.IndexOf('|');
            if (pipe < 0) continue;
            var prefix = int.Parse(line.AsSpan(0, pipe), CultureInfo.InvariantCulture);
            map[prefix] = line.Substring(pipe + 1);
        }
        return map;
    }

    private static SortedDictionary<long, string[]> ParseTimezoneText(string path, char splitter)
    {
        var map = new SortedDictionary<long, string[]>();
        using var reader = new StreamReader(path, Encoding.UTF8);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            line = line.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var pipe = line.IndexOf('|');
            if (pipe < 0) continue;
            var prefix = long.Parse(line.AsSpan(0, pipe), CultureInfo.InvariantCulture);
            map[prefix] = line.Substring(pipe + 1).Split(splitter, StringSplitOptions.RemoveEmptyEntries);
        }
        return map;
    }

    private static int UnknownKind(string kind)
    {
        Console.Error.WriteLine($"Unknown kind '{kind}'. Expected one of: phone, short, alternate, test.");
        return 2;
    }

    private static int BuildPerRegion(
        string inputXml,
        string outputDir,
        string filePrefix,
        bool isShortNumberMetadata,
        bool isAlternateFormatsMetadata)
    {
        // Double-checked skip: even though MSBuild's Inputs/Outputs gating skips this target
        // when outputs are up-to-date, three concurrent inner per-TFM builds can all pass that
        // gate on a fresh build (no outputs yet, all see "rebuild needed") and queue behind the
        // Mutex acquired in Main(). The first invocation does the work; subsequent ones must
        // re-check here and skip, otherwise their concurrent re-writes race with the C#
        // compiler reading already-embedded resources from a sibling inner build.
        if (IsOutputUpToDate(inputXml, outputDir, filePrefix))
            return 0;

        using var input = File.OpenRead(inputXml);
        var metadataList = BuildMetadataFromXml.BuildPhoneMetadataFromStream(
            input,
            liteBuild: false,
            specialBuild: false,
            isShortNumberMetadata: isShortNumberMetadata,
            isAlternateFormatsMetadata: isAlternateFormatsMetadata);

        var written = 0;
        foreach (var metadata in metadataList)
        {
            var key = MakeFileNameKey(metadata, isAlternateFormatsMetadata);
            var path = Path.Join(outputDir, Path.GetFileName($"{filePrefix}_{key}"));
            using var gz = new GZipStream(File.Create(path), CompressionLevel.SmallestSize);
            BuildMetadataFromBin.WriteMetadata(gz, metadata);
            written++;
        }

        Console.Out.WriteLine($"PhoneNumbers.MetadataBuilder: wrote {written} {filePrefix}_* file(s) to {outputDir}");
        return 0;
    }

    /// <summary>
    /// Builds the per-file suffix Java's <c>MultiFileModeFileNameProvider</c> would: region code
    /// for geographical entries, country-calling-code for non-geographical / alternate-format
    /// entries (which don't have a meaningful region code).
    /// </summary>
    private static string MakeFileNameKey(PhoneMetadata metadata, bool isAlternateFormatsMetadata)
    {
        if (isAlternateFormatsMetadata)
            return metadata.CountryCode.ToString(CultureInfo.InvariantCulture);
        if (string.IsNullOrEmpty(metadata.Id) || metadata.Id == NonGeoEntityRegionCode)
            return metadata.CountryCode.ToString(CultureInfo.InvariantCulture);
        return metadata.Id;
    }
}
