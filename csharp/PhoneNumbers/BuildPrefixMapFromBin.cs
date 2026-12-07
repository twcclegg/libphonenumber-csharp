#nullable disable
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
using System.ComponentModel;
using System.IO;
using System.Text;

namespace PhoneNumbers
{
    /// <summary>
    /// Binary serializer/deserializer for the prefix maps that back
    /// <see cref="PhoneNumberOfflineGeocoder"/> (phone-prefix → location-string) and
    /// <see cref="PhoneNumberToTimeZonesMapper"/> (phone-prefix → list of IANA tz names). Replaces
    /// the runtime text/zip parsing path with a direct read of pre-serialized data.
    /// </summary>
    /// <remarks>
    /// Two distinct file formats — one for area-code maps (int prefix, string description) and one
    /// for timezone maps (long prefix, string[] descriptions). Each gets its own magic so the
    /// reader can fail loudly if a caller passes the wrong stream.
    /// </remarks>
    // Implementation detail: reads the binary prefix maps the build pipeline emits. Public
    // only because the port mirrored Java's class layout, not because callers are meant to
    // reach it; hidden from IntelliSense and from the generated API reference.
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class BuildPrefixMapFromBin
    {
        // Magic + version layout matches BuildMetadataFromBin so future tooling can sniff a stream.
        internal const int AreaCodeMapMagic = 0x504E4143; // 'P','N','A','C'
        internal const int TimezoneMapMagic = 0x504E5454; // 'P','N','T','T'
        internal const int LocaleNamesMagic = 0x504E4C4E; // 'P','N','L','N'
        internal const byte FormatVersion = 1;

        // --- Area code map (int → string) ---------------------------------------------

        public static void WriteAreaCodeMap(Stream stream, SortedDictionary<int, string> map)
        {
            using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
            writer.Write(AreaCodeMapMagic);
            writer.Write(FormatVersion);
            writer.Write(map.Count);
            foreach (var entry in map)
            {
                writer.Write(entry.Key);
                writer.Write(entry.Value ?? "");
            }
        }

        /// <summary>Reads a map written by <see cref="WriteAreaCodeMap"/>.</summary>
        /// <exception cref="InvalidDataException">The stream is not an area-code map, has an
        /// unsupported version, or is corrupt or truncated.</exception>
        public static SortedDictionary<int, string> ReadAreaCodeMap(Stream stream)
        {
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            try
            {
                return ReadAreaCodeMapBody(reader);
            }
            catch (Exception e) when (IsTruncationOrBadEncoding(e))
            {
                throw Corrupt("area-code map", e);
            }
        }

        private static SortedDictionary<int, string> ReadAreaCodeMapBody(BinaryReader reader)
        {
            var magic = reader.ReadInt32();
            if (magic != AreaCodeMapMagic)
                throw new InvalidDataException(
                    $"Unexpected area-code-map magic 0x{magic:X8} (expected 0x{AreaCodeMapMagic:X8}).");
            var version = reader.ReadByte();
            if (version != FormatVersion)
                throw new InvalidDataException(
                    $"Unsupported area-code-map version {version} (expected {FormatVersion}).");

            var count = ReadCount(reader, "area-code-map entry");
            var map = new SortedDictionary<int, string>();
            for (var i = 0; i < count; i++)
            {
                var prefix = reader.ReadInt32();
                var description = reader.ReadString();
                map[prefix] = description;
            }
            return map;
        }

        // --- Timezone map (long → string[]) -------------------------------------------

        public static void WriteTimezoneMap(Stream stream, SortedDictionary<long, string[]> map)
        {
            using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
            writer.Write(TimezoneMapMagic);
            writer.Write(FormatVersion);
            writer.Write(map.Count);
            foreach (var entry in map)
            {
                writer.Write(entry.Key);
                var zones = entry.Value ?? [];
                writer.Write(zones.Length);
                for (var i = 0; i < zones.Length; i++)
                    writer.Write(zones[i] ?? "");
            }
        }

        /// <summary>Reads a map written by <see cref="WriteTimezoneMap"/>.</summary>
        /// <exception cref="InvalidDataException">The stream is not a timezone map, has an
        /// unsupported version, or is corrupt or truncated.</exception>
        public static SortedDictionary<long, string[]> ReadTimezoneMap(Stream stream)
        {
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            try
            {
                return ReadTimezoneMapBody(reader);
            }
            catch (Exception e) when (IsTruncationOrBadEncoding(e))
            {
                throw Corrupt("timezone map", e);
            }
        }

        private static SortedDictionary<long, string[]> ReadTimezoneMapBody(BinaryReader reader)
        {
            var magic = reader.ReadInt32();
            if (magic != TimezoneMapMagic)
                throw new InvalidDataException(
                    $"Unexpected timezone-map magic 0x{magic:X8} (expected 0x{TimezoneMapMagic:X8}).");
            var version = reader.ReadByte();
            if (version != FormatVersion)
                throw new InvalidDataException(
                    $"Unsupported timezone-map version {version} (expected {FormatVersion}).");

            var count = ReadCount(reader, "timezone-map entry");
            var map = new SortedDictionary<long, string[]>();
            for (var i = 0; i < count; i++)
            {
                var prefix = reader.ReadInt64();
                var zoneCount = ReadCount(reader, "time zone");
                // Sized from the count only up to a bound: the count comes from the stream, and
                // trusting it would let a few corrupt bytes request gigabytes. Real entries hold a
                // handful of zones, so they still get an exact-size array up front.
                var zones = new string[Math.Min(zoneCount, MaxPreallocatedZones)];
                for (var j = 0; j < zoneCount; j++)
                {
                    if (j == zones.Length)
                        Array.Resize(ref zones, (int)Math.Min((long)zones.Length * 2, zoneCount));
                    zones[j] = reader.ReadString();
                }
                map[prefix] = zones;
            }
            return map;
        }

        // --- Locale country names (language → name), one file per country ----------------

        public static void WriteLocaleNames(Stream stream, SortedDictionary<string, string> names)
        {
            using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
            writer.Write(LocaleNamesMagic);
            writer.Write(FormatVersion);
            writer.Write(names.Count);
            foreach (var entry in names)
            {
                writer.Write(entry.Key);
                writer.Write(entry.Value ?? "");
            }
        }

        /// <summary>Reads a table written by <see cref="WriteLocaleNames"/>.</summary>
        /// <exception cref="InvalidDataException">The stream is not a locale-names table, has an
        /// unsupported version, or is corrupt or truncated.</exception>
        public static Dictionary<string, string> ReadLocaleNames(Stream stream)
        {
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            try
            {
                return ReadLocaleNamesBody(reader);
            }
            catch (Exception e) when (IsTruncationOrBadEncoding(e))
            {
                throw Corrupt("locale-names table", e);
            }
        }

        private static Dictionary<string, string> ReadLocaleNamesBody(BinaryReader reader)
        {
            var magic = reader.ReadInt32();
            if (magic != LocaleNamesMagic)
                throw new InvalidDataException(
                    $"Unexpected locale-names magic 0x{magic:X8} (expected 0x{LocaleNamesMagic:X8}).");
            var version = reader.ReadByte();
            if (version != FormatVersion)
                throw new InvalidDataException(
                    $"Unsupported locale-names version {version} (expected {FormatVersion}).");

            var count = ReadCount(reader, "locale name");
            // Ordinal comparison to match the lookups this feeds, which pass language codes
            // through unchanged from the caller's Locale. Capacity is bounded for the same reason
            // as the zone arrays in ReadTimezoneMap; a real table is far below the bound.
            var names = new Dictionary<string, string>(
                Math.Min(count, MaxPreallocatedLocaleNames), StringComparer.Ordinal);
            for (var i = 0; i < count; i++)
            {
                var language = reader.ReadString();
                names[language] = reader.ReadString();
            }
            return names;
        }

        // --- Shared validation -----------------------------------------------------------

        // Upper bounds on how much a count read from the stream may preallocate. Larger counts are
        // still accepted, but storage then grows as entries are actually read, so a corrupt count
        // fails at the end of the stream instead of in a multi-gigabyte allocation.
        private const int MaxPreallocatedZones = 64;
        private const int MaxPreallocatedLocaleNames = 1024;

        private static int ReadCount(BinaryReader reader, string what)
        {
            var count = reader.ReadInt32();
            if (count < 0)
                throw new InvalidDataException($"Negative {what} count {count}.");
            return count;
        }

        // BinaryReader reports a stream that ends early as EndOfStreamException, a malformed string
        // length prefix as FormatException, and a negative string length as a plain IOException.
        // All three mean the data is corrupt; InvalidDataException is not an IOException, so it
        // never matches here.
        private static bool IsTruncationOrBadEncoding(Exception e)
            => e is EndOfStreamException or FormatException
                || e.GetType() == typeof(IOException);

        private static InvalidDataException Corrupt(string what, Exception inner)
            => new($"Corrupt or truncated {what}: {inner.Message}", inner);
    }
}
