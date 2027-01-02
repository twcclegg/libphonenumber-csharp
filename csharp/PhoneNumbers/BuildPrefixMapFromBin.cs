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
using System.Buffers.Binary;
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
        // Version 1 was a plain list of (prefix, description) pairs.
        internal const byte AreaCodeMapFormatVersion = 2;

        // --- Area code map (int → string) ---------------------------------------------

        // Layout, little-endian, "varint" being an unsigned LEB128 integer:
        //
        //   int32    AreaCodeMapMagic
        //   byte     AreaCodeMapFormatVersion
        //   int32    number of bytes that follow
        //   byte     1 when FlyweightMapStorage is the smaller strategy for the map, otherwise 0
        //   int32    number of entries
        //   int32    number of distinct descriptions
        //   varint   per entry: prefix minus the previous entry's, in ascending prefix order
        //   varint   per distinct description: its length in UTF-16 code units, in ordinal order
        //   int16/32 per entry: index of its description (int32 only if an index needs it)
        //   bytes    the distinct descriptions as UTF-8, back to back
        //
        // The arrays are the ones the storage strategies hold, so loading a map parses and sorts
        // nothing. Prefixes are stored as differences because that takes 40% off the compressed size.

        public static void WriteAreaCodeMap(Stream stream, SortedDictionary<int, string> map)
        {
            // Copied to be certain of ascending order whatever comparer the caller's map uses.
            var entries = new SortedDictionary<int, string>(map);

            var poolSet = new HashSet<string>(StringComparer.Ordinal);
            long totalDescriptionLength = 0;
            var maxPrefix = 0;
            foreach (var entry in entries)
            {
                poolSet.Add(entry.Value ?? "");
                totalDescriptionLength += entry.Value?.Length ?? 0;
                maxPrefix = entry.Key;
            }
            var pool = new string[poolSet.Count];
            poolSet.CopyTo(pool);
            Array.Sort(pool, StringComparer.Ordinal);

            var poolIndexes = new Dictionary<string, int>(pool.Length, StringComparer.Ordinal);
            long poolLength = 0;
            for (var i = 0; i < pool.Length; i++)
            {
                poolIndexes.Add(pool[i], i);
                poolLength += pool[i].Length;
            }

            // What the GetStorageSize of each strategy would return.
            var useShortIndexes = WordArray.FitsInShort(pool.Length - 1);
            var bytesPerFlyweightEntry = (WordArray.FitsInShort(maxPrefix) ? sizeof(short) : sizeof(int))
                + (useShortIndexes ? sizeof(short) : sizeof(int));
            var flyweightSize = (long)entries.Count * bytesPerFlyweightEntry + poolLength;
            var defaultSize = (long)entries.Count * sizeof(int) + totalDescriptionLength;

            using var payload = new MemoryStream();
            using (var writer = new BinaryWriter(payload, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write((byte)(flyweightSize < defaultSize ? 1 : 0));
                writer.Write(entries.Count);
                writer.Write(pool.Length);

                var previousPrefix = 0;
                foreach (var entry in entries)
                {
                    WriteVarint(writer, unchecked((uint)(entry.Key - previousPrefix)));
                    previousPrefix = entry.Key;
                }
                foreach (var description in pool)
                    WriteVarint(writer, (uint)description.Length);
                foreach (var entry in entries)
                {
                    var index = poolIndexes[entry.Value ?? ""];
                    if (useShortIndexes)
                        writer.Write((short)index);
                    else
                        writer.Write(index);
                }
                foreach (var description in pool)
                    writer.Write(Encoding.UTF8.GetBytes(description));
            }

            using var header = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
            header.Write(AreaCodeMapMagic);
            header.Write(AreaCodeMapFormatVersion);
            header.Write((int)payload.Length);
            header.Write(payload.GetBuffer(), 0, (int)payload.Length);
        }

        private static void WriteVarint(BinaryWriter writer, uint value)
        {
            for (; value >= 0x80; value >>= 7)
                writer.Write((byte)(value | 0x80));
            writer.Write((byte)value);
        }

        public static SortedDictionary<int, string> ReadAreaCodeMap(Stream stream)
        {
            var data = ReadAreaCodeMapData(stream);
            var map = new SortedDictionary<int, string>();
            for (var i = 0; i < data.Prefixes.Length; i++)
                map[data.Prefixes[i]] = data.DescriptionPool[data.DescriptionIndexes[i]];
            return map;
        }

        /// <summary>
        /// Reads what <see cref="WriteAreaCodeMap"/> wrote. The first lookup for a country waits for
        /// this, and the largest maps have over 100,000 entries, so the whole map is read from the
        /// stream at once and the work per entry is kept to a few array accesses. That matters most
        /// where the code is interpreted and every call is expensive, as in Blazor WebAssembly.
        /// </summary>
        /// <exception cref="InvalidDataException">The data is truncated or is not an area code map
        /// of the supported version.</exception>
        internal static AreaCodeMapData ReadAreaCodeMapData(Stream stream)
        {
            CheckHeader(stream, AreaCodeMapMagic, AreaCodeMapFormatVersion, "area-code-map");
            var payloadLength = BinaryPrimitives.ReadInt32LittleEndian(ReadExactly(stream, sizeof(int)));
            var payload = ReadExactly(stream, payloadLength);
            const int countsLength = 1 + sizeof(int) + sizeof(int);
            if (payload.Length < countsLength || payload[0] > 1)
                throw CorruptMap();
            var entryCount = BinaryPrimitives.ReadInt32LittleEndian(payload.AsSpan(1));
            var poolCount = BinaryPrimitives.ReadInt32LittleEndian(payload.AsSpan(1 + sizeof(int)));
            // Every entry and every description takes at least a byte, so this bounds the arrays below.
            if ((uint)entryCount > (uint)payload.Length || (uint)poolCount > (uint)payload.Length)
                throw CorruptMap();

            var position = countsLength;
            var prefixes = new int[entryCount];
            var prefix = 0;
            for (var i = 0; i < prefixes.Length; i++)
            {
                var previousPrefix = prefix;
                prefix = unchecked(prefix + (int)ReadVarint(payload, ref position));
                if (prefix <= previousPrefix && i > 0)
                    throw CorruptMap();
                prefixes[i] = prefix;
            }

            var descriptionLengths = new int[poolCount];
            for (var i = 0; i < descriptionLengths.Length; i++)
                descriptionLengths[i] = (int)ReadVarint(payload, ref position);

            var descriptionIndexes = ReadDescriptionIndexes(payload, ref position, entryCount, poolCount);

            return new AreaCodeMapData
            {
                Prefixes = prefixes,
                DescriptionPool = ReadDescriptionPool(payload, position, descriptionLengths),
                DescriptionIndexes = descriptionIndexes,
                IsFlyweightSmaller = payload[0] == 1
            };
        }

        private static WordArray ReadDescriptionIndexes(byte[] payload, ref int position, int entryCount, int poolCount)
        {
            var useShorts = WordArray.FitsInShort(poolCount - 1);
            var lengthInBytes = (long)entryCount * (useShorts ? sizeof(short) : sizeof(int));
            if (lengthInBytes > payload.Length - position)
                throw CorruptMap();

            var start = position;
            position += (int)lengthInBytes;
            if (useShorts)
            {
                var shorts = new short[entryCount];
                Buffer.BlockCopy(payload, start, shorts, 0, (int)lengthInBytes);
                for (var i = 0; i < shorts.Length; i++)
                {
                    if (!BitConverter.IsLittleEndian)
                        shorts[i] = BinaryPrimitives.ReverseEndianness(shorts[i]);
                    if ((uint)shorts[i] >= (uint)poolCount)
                        throw CorruptMap();
                }
                return new WordArray(shorts);
            }

            var ints = new int[entryCount];
            Buffer.BlockCopy(payload, start, ints, 0, (int)lengthInBytes);
            for (var i = 0; i < ints.Length; i++)
            {
                if (!BitConverter.IsLittleEndian)
                    ints[i] = BinaryPrimitives.ReverseEndianness(ints[i]);
                if ((uint)ints[i] >= (uint)poolCount)
                    throw CorruptMap();
            }
            return new WordArray(ints);
        }

        private static string[] ReadDescriptionPool(byte[] payload, int position, int[] lengths)
        {
            // Decoded in one go and then cut up, rather than decoded one by one.
            var descriptions = Encoding.UTF8.GetString(payload, position, payload.Length - position);
            var pool = new string[lengths.Length];
            var start = 0;
            for (var i = 0; i < pool.Length; i++)
            {
                var length = lengths[i];
                if ((uint)length > (uint)(descriptions.Length - start))
                    throw CorruptMap();
                pool[i] = descriptions.Substring(start, length);
                start += length;
            }
            if (start != descriptions.Length)
                throw CorruptMap();
            return pool;
        }

        private static int ReadInt32(byte[] bytes, ref int position)
        {
            if (bytes.Length - position < sizeof(int))
                throw CorruptMap();
            var value = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(position));
            position += sizeof(int);
            return value;
        }

        private static uint ReadVarint(byte[] bytes, ref int position)
        {
            uint value = 0;
            for (var shift = 0; shift < 32 && position < bytes.Length; shift += 7)
            {
                uint b = bytes[position++];
                value |= (b & 0x7F) << shift;
                if (b < 0x80)
                    return value;
            }
            throw CorruptMap();
        }

        private static void CheckHeader(Stream stream, int expectedMagic, byte expectedVersion, string kind)
        {
            var magic = BinaryPrimitives.ReadInt32LittleEndian(ReadExactly(stream, sizeof(int)));
            if (magic != expectedMagic)
                throw new InvalidDataException(
                    $"Unexpected {kind} magic 0x{magic:X8} (expected 0x{expectedMagic:X8}).");
            var version = ReadExactly(stream, 1)[0];
            if (version != expectedVersion)
                throw new InvalidDataException(
                    $"Unsupported {kind} version {version} (expected {expectedVersion}).");
        }

        // The length may come from corrupt data, and a GZipStream can't tell how much there really is.
        // So beyond a size no shipped map comes near, memory is only taken as the bytes turn up.
        private static byte[] ReadExactly(Stream stream, int length)
        {
            const int trustedLength = 1024 * 1024;
            if (length < 0)
                throw CorruptMap();
            var bytes = new byte[Math.Min(length, trustedLength)];
            var count = 0;
            while (count < length)
            {
                if (count == bytes.Length)
                    Array.Resize(ref bytes, (int)Math.Min(length, 2L * count));
                var read = stream.Read(bytes, count, bytes.Length - count);
                if (read == 0)
                    throw CorruptMap();
                count += read;
            }
            return bytes;
        }

        // Not Stream.CopyTo: it reads through a pooled buffer, which the process then holds on to.
        private static byte[] ReadToEnd(Stream stream)
        {
            var bytes = new byte[128 * 1024];
            var count = 0;
            int read;
            while ((read = stream.Read(bytes, count, bytes.Length - count)) > 0)
            {
                count += read;
                if (count == bytes.Length)
                    Array.Resize(ref bytes, 2 * count);
            }
            Array.Resize(ref bytes, count);
            return bytes;
        }

        private static InvalidDataException CorruptMap() =>
            new InvalidDataException("The prefix map is truncated or corrupt.");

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

        public static SortedDictionary<long, string[]> ReadTimezoneMap(Stream stream)
        {
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            var magic = reader.ReadInt32();
            if (magic != TimezoneMapMagic)
                throw new InvalidDataException(
                    $"Unexpected timezone-map magic 0x{magic:X8} (expected 0x{TimezoneMapMagic:X8}).");
            var version = reader.ReadByte();
            if (version != FormatVersion)
                throw new InvalidDataException(
                    $"Unsupported timezone-map version {version} (expected {FormatVersion}).");

            var count = reader.ReadInt32();
            var map = new SortedDictionary<long, string[]>();
            for (var i = 0; i < count; i++)
            {
                var prefix = reader.ReadInt64();
                var zoneCount = reader.ReadInt32();
                var zones = new string[zoneCount];
                for (var j = 0; j < zoneCount; j++)
                    zones[j] = reader.ReadString();
                map[prefix] = zones;
            }
            return map;
        }

        /// <summary>
        /// Reads the same data as <see cref="ReadTimezoneMap"/>, into a lookup table and faster: the
        /// stream is read to its end at once, nothing is sorted, and a run of prefixes with the same
        /// zones, which is most of them, is decoded once and shares one array.
        /// </summary>
        /// <exception cref="InvalidDataException">The data is truncated or is not a timezone map of the
        /// supported version.</exception>
        internal static Dictionary<long, string[]> ReadTimezoneLookup(Stream stream)
        {
            CheckHeader(stream, TimezoneMapMagic, FormatVersion, "timezone-map");
            var bytes = ReadToEnd(stream);

            var position = 0;
            var count = ReadInt32(bytes, ref position);
            if ((uint)count > (uint)bytes.Length)
                throw CorruptMap();
            var map = new Dictionary<long, string[]>(count);
            string[] zones = null;
            var encodedZones = Array.Empty<byte>().AsSpan();
            for (var i = 0; i < count; i++)
            {
                if (bytes.Length - position < sizeof(long))
                    throw CorruptMap();
                var prefix = BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(position));
                position += sizeof(long);

                // The encoding states its own length, so bytes that start the same are the same zones.
                if (zones != null && bytes.AsSpan(position).StartsWith(encodedZones))
                {
                    position += encodedZones.Length;
                }
                else
                {
                    var start = position;
                    zones = ReadZones(bytes, ref position);
                    encodedZones = bytes.AsSpan(start, position - start);
                }
                map[prefix] = zones;
            }
            return map;
        }

        private static string[] ReadZones(byte[] bytes, ref int position)
        {
            var count = ReadInt32(bytes, ref position);
            if ((uint)count > (uint)(bytes.Length - position))
                throw CorruptMap();
            var zones = new string[count];
            for (var i = 0; i < zones.Length; i++)
            {
                // BinaryWriter's string length prefix, in bytes.
                var length = ReadVarint(bytes, ref position);
                if (length > (uint)(bytes.Length - position))
                    throw CorruptMap();
                zones[i] = Encoding.UTF8.GetString(bytes, position, (int)length);
                position += (int)length;
            }
            return zones;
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

        public static Dictionary<string, string> ReadLocaleNames(Stream stream)
        {
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            var magic = reader.ReadInt32();
            if (magic != LocaleNamesMagic)
                throw new InvalidDataException(
                    $"Unexpected locale-names magic 0x{magic:X8} (expected 0x{LocaleNamesMagic:X8}).");
            var version = reader.ReadByte();
            if (version != FormatVersion)
                throw new InvalidDataException(
                    $"Unsupported locale-names version {version} (expected {FormatVersion}).");

            var count = reader.ReadInt32();
            // Ordinal comparison to match the lookups this feeds, which pass language codes
            // through unchanged from the caller's Locale.
            var names = new Dictionary<string, string>(count, StringComparer.Ordinal);
            for (var i = 0; i < count; i++)
            {
                var language = reader.ReadString();
                names[language] = reader.ReadString();
            }
            return names;
        }
    }
}
