#nullable disable
/*
 * Copyright (C) 2013 The Libphonenumber Authors
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;

namespace PhoneNumbers
{
    /// <summary>
    /// A helper class that handles file loading and prefix-based lookup of phone number mappings.
    /// </summary>
    internal class PrefixFileReader
    {
        private readonly MappingFileProvider mappingFileProvider;
        private readonly ConcurrentDictionary<string, Lazy<AreaCodeMap>> availablePhonePrefixMaps =
            new ConcurrentDictionary<string, Lazy<AreaCodeMap>>();
        // Caches GetFileName results to avoid StringBuilder allocations on every lookup.
        private readonly ConcurrentDictionary<(int, string, string, string), string> _fileNameCache =
            new ConcurrentDictionary<(int, string, string, string), string>();
        // Pre-allocated delegates to avoid closure re-allocation on every GetOrAdd call.
        private readonly Func<(int, string, string, string), string> _fileNameFactory;
        private readonly Func<string, Lazy<AreaCodeMap>> _areaCodeMapFactory;
        private readonly string phonePrefixDataDirectory;
        private readonly Assembly assembly;

        internal PrefixFileReader(string phonePrefixDataDirectory, Assembly asm = null)
        {
            asm ??= typeof(PrefixFileReader).Assembly;
            var prefix = asm.GetName().Name + "." + phonePrefixDataDirectory;
            var files = LoadFileNamesFromManifestResources(asm, prefix);
            mappingFileProvider = new MappingFileProvider();
            mappingFileProvider.ReadFileConfigs(files);
            assembly = asm;
            this.phonePrefixDataDirectory = prefix;
            _fileNameFactory = k => mappingFileProvider.GetFileName(k.Item1, k.Item2, k.Item3, k.Item4);
            _areaCodeMapFactory = key => new Lazy<AreaCodeMap>(() => LoadAreaCodeMapFromFile(key));
        }

        // Resources follow the pattern "{AssemblyName}.{prefix}{lang}.{cc}"
        // e.g. "PhoneNumbers.carrier.en.1" or "PhoneNumbers.Test.carrier.zh_Hant.852".
        private static SortedDictionary<int, HashSet<string>> LoadFileNamesFromManifestResources(
            Assembly asm, string prefix)
        {
            var files = new SortedDictionary<int, HashSet<string>>();
            foreach (var name in asm.GetManifestResourceNames())
            {
                if (!name.StartsWith(prefix, StringComparison.Ordinal))
                    continue;
                // The last segment is the country calling code; everything between it and the prefix is
                // the language, e.g. "en.44" or "zh_Hant.852".
                var separator = name.LastIndexOf('.');
                if (separator <= prefix.Length)
                    continue;
                if (!int.TryParse(name.Substring(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture,
                    out var country))
                    continue;

                var lang = name.Substring(prefix.Length, separator - prefix.Length);
                if (!files.TryGetValue(country, out var languages))
                    files[country] = languages = new HashSet<string>();
                languages.Add(lang);
            }
            return files;
        }

        /// <summary>
        /// Returns a text description in the given language for the given phone number.
        /// Falls back to English when no mapping exists for the requested language,
        /// except for Chinese, Japanese, and Korean.
        /// </summary>
        internal string GetDescriptionForNumber(PhoneNumber number, string lang, string script, string region)
        {
            var countryCallingCode = number.CountryCode;
            var phonePrefixDescriptions = GetPhonePrefixDescriptions(countryCallingCode, lang, script, region);
            var description = phonePrefixDescriptions?.Lookup(number);
            if (string.IsNullOrEmpty(description) && MayFallBackToEnglish(lang))
            {
                var defaultMap = GetPhonePrefixDescriptions(countryCallingCode, "en", "", "");
                if (defaultMap == null)
                    return "";
                description = defaultMap.Lookup(number);
            }
            return description ?? "";
        }

        private static bool MayFallBackToEnglish(string lang) =>
            lang is not "zh" and not "ja" and not "ko";

        private AreaCodeMap GetPhonePrefixDescriptions(int prefixMapKey, string language, string script, string region)
        {
            var fileName = _fileNameCache.GetOrAdd((prefixMapKey, language, script, region), _fileNameFactory);
            if (fileName.Length == 0)
                return null;

            return availablePhonePrefixMaps.GetOrAdd(fileName, _areaCodeMapFactory).Value;
        }

        private AreaCodeMap LoadAreaCodeMapFromFile(string fileName)
        {
            var resName = phonePrefixDataDirectory + fileName;
            using var raw = assembly.GetManifestResourceStream(resName)
                ?? throw new MissingMetadataException(
                    $"Prefix map resource '{resName}' not found on assembly '{assembly.GetName().Name}'.");
            using var fp = new GZipStream(raw, CompressionMode.Decompress);

            var data = BuildPrefixMapFromBin.ReadAreaCodeMapData(fp);
            var areaCodeMap = new AreaCodeMap();
            areaCodeMap.ReadAreaCodeMapData(data);
            return areaCodeMap;
        }
    }
}
