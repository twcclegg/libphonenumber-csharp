using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Xunit;

namespace PhoneNumbers.Test
{
    public class TestBuildPrefixMapFromBin
    {
        [Fact]
        public void TestAreaCodeMap_WriteAndRead_VerifiesIntegrity()
        {
            var testMap = new SortedDictionary<int, string>
            {
                { 1, "US" },
                { 41, "Switzerland" },
                { 412, "Unknown" }
            };

            using var memoryStream = new MemoryStream();
            BuildPrefixMapFromBin.WriteAreaCodeMap(memoryStream, testMap);

            memoryStream.Position = 0;

            var deserializedMap = BuildPrefixMapFromBin.ReadAreaCodeMap(memoryStream);

            Assert.Equal(testMap.Count, deserializedMap.Count);
            foreach (var kvp in testMap)
            {
                Assert.True(deserializedMap.TryGetValue(kvp.Key, out var value));
                Assert.Equal(kvp.Value, value);
            }
        }

        [Fact]
        public void TestAreaCodeMap_EmptyMap_RoundTrips()
        {
            var testMap = new SortedDictionary<int, string>();

            using var memoryStream = new MemoryStream();
            BuildPrefixMapFromBin.WriteAreaCodeMap(memoryStream, testMap);
            memoryStream.Position = 0;

            var deserializedMap = BuildPrefixMapFromBin.ReadAreaCodeMap(memoryStream);
            Assert.Empty(deserializedMap);
        }

        [Fact]
        public void TestAreaCodeMap_InvalidMagic_ThrowsInvalidDataException()
        {
            using var memoryStream = new MemoryStream();
            using (var writer = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(0x12345678);
            }

            memoryStream.Position = 0;
            var ex = Assert.Throws<InvalidDataException>(() => BuildPrefixMapFromBin.ReadAreaCodeMap(memoryStream));
            Assert.Contains("Unexpected area-code-map magic", ex.Message);
        }

        [Fact]
        public void TestAreaCodeMap_WrongVersion_ThrowsInvalidDataException()
        {
            using var memoryStream = new MemoryStream();
            using (var writer = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(BuildPrefixMapFromBin.AreaCodeMapMagic);
                writer.Write((byte)(BuildPrefixMapFromBin.AreaCodeMapFormatVersion + 1));
            }

            memoryStream.Position = 0;
            var ex = Assert.Throws<InvalidDataException>(() => BuildPrefixMapFromBin.ReadAreaCodeMap(memoryStream));
            Assert.Contains("Unsupported area-code-map version", ex.Message);
        }

        [Fact]
        public void AreaCodeMapOfVersion1IsRejected()
        {
            using var memoryStream = new MemoryStream();
            using (var writer = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(BuildPrefixMapFromBin.AreaCodeMapMagic);
                writer.Write((byte)1);
                writer.Write(1);
                writer.Write(41);
                writer.Write("Switzerland");
            }

            memoryStream.Position = 0;
            var ex = Assert.Throws<InvalidDataException>(() => BuildPrefixMapFromBin.ReadAreaCodeMapData(memoryStream));
            Assert.Contains("Unsupported area-code-map version 1", ex.Message);
        }

        [Fact]
        public void ReadAreaCodeMapLeavesTheStreamAfterTheMap()
        {
            using var stream = new MemoryStream();
            BuildPrefixMapFromBin.WriteAreaCodeMap(stream, new SortedDictionary<int, string> { { 41, "Bern" } });
            BuildPrefixMapFromBin.WriteAreaCodeMap(stream, new SortedDictionary<int, string> { { 49, "Bonn" } });

            stream.Position = 0;

            Assert.Equal("Bern", BuildPrefixMapFromBin.ReadAreaCodeMap(stream)[41]);
            Assert.Equal("Bonn", BuildPrefixMapFromBin.ReadAreaCodeMap(stream)[49]);
        }

        [Fact]
        public void AreaCodeMapWrittenInDescendingOrderReadsInAscendingOrder()
        {
            var map = new SortedDictionary<int, string>(Comparer<int>.Create((a, b) => b.CompareTo(a)))
            {
                { 41, "Bern" }, { 4122, "Geneva" }, { 49, "Bonn" }
            };

            Assert.Equal(new[] { 41, 49, 4122 }, RoundTrip(map).Prefixes);
        }

        [Fact]
        public void EmptyAreaCodeMapLoadsAndFindsNothing()
        {
            var map = new AreaCodeMap();
            map.ReadAreaCodeMapData(RoundTrip(new SortedDictionary<int, string>()));

            Assert.Equal(0, map.GetAreaCodeMapStorage().GetNumOfEntries());
            Assert.Empty(map.GetAreaCodeMapStorage().GetPossibleLengths());
            Assert.Null(map.Lookup(new PhoneNumber.Builder().SetCountryCode(41).SetNationalNumber(446681300L).Build()));
        }

        [Fact]
        public void AreaCodeMapWithASingleEntryLoadsLikeItsSortedMap()
        {
            AssertLoadsLikeSortedMap(new SortedDictionary<int, string> { { 1, "North America" } });
        }

        [Fact]
        public void AreaCodeMapWithRepeatedEmptyAndNonAsciiDescriptionsLoadsLikeItsSortedMap()
        {
            AssertLoadsLikeSortedMap(new SortedDictionary<int, string>
            {
                { 1212, "Qu\u00e9bec" }, { 1213, "" }, { 1214, "Que\u0301bec" }, { 1215, "\u5317\u4eac" },
                { 1216, "Qu\u00e9bec" }, { 1217, "\ud83d\ude00" }, { 1218, "" }, { 1219, "Qu\u00e9bec" }
            });
        }

        [Theory]
        // Either side of the largest prefix that fits in 16 bits.
        [InlineData(short.MaxValue)]
        [InlineData(short.MaxValue + 1)]
        [InlineData(int.MaxValue)]
        public void AreaCodeMapLoadsLikeItsSortedMapWhateverThePrefixWidth(int largestPrefix)
        {
            AssertLoadsLikeSortedMap(new SortedDictionary<int, string>
            {
                { 9, "Nine" }, { 10, "Ten" }, { 99, "Nine" }, { 1000, "Ten" }, { largestPrefix, "Nine" }
            });
        }

        [Theory]
        // Either side of the largest number of descriptions whose indexes fit in 16 bits.
        [InlineData(short.MaxValue + 1)]
        [InlineData(short.MaxValue + 2)]
        public void AreaCodeMapLoadsLikeItsSortedMapWhateverTheIndexWidth(int descriptionCount)
        {
            var map = new SortedDictionary<int, string>();
            // Twice over, so that sharing descriptions pays.
            for (var i = 0; i < 2 * descriptionCount; i++)
                map[1000000 + i] = "Area " + (i % descriptionCount).ToString(CultureInfo.InvariantCulture);

            AssertLoadsLikeSortedMap(map);
        }

        [Fact]
        public void TruncatedAreaCodeMapThrowsInvalidDataException()
        {
            var bytes = SmallAreaCodeMapBytes();

            for (var length = 0; length < bytes.Length; length++)
            {
                AssertInvalid(bytes.Take(length).ToArray());
                // Not only the stream but the map inside it cut short.
                if (length >= AreaCodeMapPayloadStart)
                {
                    var truncated = bytes.Take(length).ToArray();
                    BitConverter.GetBytes(length - AreaCodeMapPayloadStart).CopyTo(truncated, AreaCodeMapPayloadStart - 4);
                    AssertInvalid(truncated);
                }
            }

            static void AssertInvalid(byte[] data)
            {
                using var seekable = new MemoryStream(data);
                Assert.Throws<InvalidDataException>(() => BuildPrefixMapFromBin.ReadAreaCodeMapData(seekable));
                // The library reads from a GZipStream, which can't tell how long it is.
                using var compressed = new MemoryStream(Compress(data));
                using var unseekable = new GZipStream(compressed, CompressionMode.Decompress);
                Assert.Throws<InvalidDataException>(() => BuildPrefixMapFromBin.ReadAreaCodeMapData(unseekable));
            }
        }

        [Fact]
        public void CorruptAreaCodeMapNeverFailsWithAnythingButInvalidDataException()
        {
            var bytes = SmallAreaCodeMapBytes();
            var rejected = 0;
            for (var position = 0; position < bytes.Length; position++)
            {
                foreach (var value in new byte[] { 0, 1, 0x7F, 0x80, 0xFF })
                {
                    var corrupt = (byte[])bytes.Clone();
                    corrupt[position] = value;
                    try
                    {
                        using var stream = new MemoryStream(corrupt);
                        var map = new AreaCodeMap();
                        map.ReadAreaCodeMapData(BuildPrefixMapFromBin.ReadAreaCodeMapData(stream));
                        // What is accepted has to be usable to the last entry.
                        _ = map.ToString();
                    }
                    catch (InvalidDataException)
                    {
                        rejected++;
                    }
                }
            }
            Assert.NotEqual(0, rejected);
        }

        [Fact]
        public void AreaCodeMapWithADescriptionIndexOutOfRangeThrowsInvalidDataException()
        {
            var bytes = SmallAreaCodeMapBytes();
            // Three 16-bit indexes, followed by the descriptions "Bern" and "Bonn".
            bytes[bytes.Length - "BernBonn".Length - 2] = 2;

            using var stream = new MemoryStream(bytes);
            Assert.Throws<InvalidDataException>(() => BuildPrefixMapFromBin.ReadAreaCodeMapData(stream));
        }

        [Fact]
        public void EveryShippedAreaCodeMapLoadsLikeItsSortedMap()
        {
            var assembly = typeof(PhoneNumberUtil).Assembly;
            var names = assembly.GetManifestResourceNames()
                .Where(name => name.StartsWith("PhoneNumbers.geocoding.", StringComparison.Ordinal)
                    || name.StartsWith("PhoneNumbers.carrier.", StringComparison.Ordinal))
                .ToList();
            Assert.Contains("PhoneNumbers.geocoding.en.1", names);
            Assert.Contains("PhoneNumbers.geocoding.zh.86", names);
            Assert.Contains("PhoneNumbers.carrier.en.44", names);

            foreach (var name in names)
            {
                var bytes = Decompress(assembly, name);
                using var stream = new MemoryStream(bytes);
                var sortedMap = BuildPrefixMapFromBin.ReadAreaCodeMap(stream);
                stream.Position = 0;
                var loaded = new AreaCodeMap();
                loaded.ReadAreaCodeMapData(BuildPrefixMapFromBin.ReadAreaCodeMapData(stream));

                AssertSameStorage(new AreaCodeMap().GetSmallerMapStorage(sortedMap), loaded.GetAreaCodeMapStorage());
            }
        }

        private const int AreaCodeMapPayloadStart = 9;

        private static byte[] SmallAreaCodeMapBytes()
        {
            using var stream = new MemoryStream();
            BuildPrefixMapFromBin.WriteAreaCodeMap(stream,
                new SortedDictionary<int, string> { { 4131, "Bern" }, { 4132, "Bern" }, { 49228, "Bonn" } });
            return stream.ToArray();
        }

        private static AreaCodeMapData RoundTrip(SortedDictionary<int, string> map)
        {
            using var stream = new MemoryStream();
            BuildPrefixMapFromBin.WriteAreaCodeMap(stream, map);
            stream.Position = 0;
            return BuildPrefixMapFromBin.ReadAreaCodeMapData(stream);
        }

        private static void AssertLoadsLikeSortedMap(SortedDictionary<int, string> map)
        {
            var data = RoundTrip(map);

            var expectedFlyweight = new FlyweightMapStorage();
            expectedFlyweight.ReadFromSortedMap(map);
            AssertSameStorage(expectedFlyweight, FlyweightMapStorage.FromData(data));

            var expectedDefault = new DefaultMapStorage();
            expectedDefault.ReadFromSortedMap(map);
            AssertSameStorage(expectedDefault, DefaultMapStorage.FromData(data));

            var loaded = new AreaCodeMap();
            loaded.ReadAreaCodeMapData(data);
            AssertSameStorage(new AreaCodeMap().GetSmallerMapStorage(map), loaded.GetAreaCodeMapStorage());
        }

        private static void AssertSameStorage(AreaCodeMapStorageStrategy expected, AreaCodeMapStorageStrategy actual)
        {
            Assert.IsType(expected.GetType(), actual);
            Assert.Equal(expected.GetNumOfEntries(), actual.GetNumOfEntries());
            Assert.Equal(expected.GetPossibleLengths(), actual.GetPossibleLengths());
            Assert.Equal(expected.GetStorageSize(), actual.GetStorageSize());
            Assert.Equal(expected.ToString(), actual.ToString());
        }

        private static byte[] Decompress(System.Reflection.Assembly assembly, string resourceName)
        {
            using var resource = assembly.GetManifestResourceStream(resourceName)!;
            using var gzip = new GZipStream(resource, CompressionMode.Decompress);
            using var decompressed = new MemoryStream();
            gzip.CopyTo(decompressed);
            return decompressed.ToArray();
        }

        private static byte[] Compress(byte[] data)
        {
            using var compressed = new MemoryStream();
            using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest))
                gzip.Write(data, 0, data.Length);
            return compressed.ToArray();
        }

        [Fact]
        public void TestTimezoneMap_WriteAndRead_VerifiesIntegrity()
        {
            var testMap = new SortedDictionary<long, string[]>
            {
                { 1212, new[] { "America/New_York" } },
                { 41, new[] { "Europe/Zurich", "Europe/Vaduz" } }
            };

            using var memoryStream = new MemoryStream();
            BuildPrefixMapFromBin.WriteTimezoneMap(memoryStream, testMap);

            memoryStream.Position = 0;

            var deserializedMap = BuildPrefixMapFromBin.ReadTimezoneMap(memoryStream);

            Assert.Equal(testMap.Count, deserializedMap.Count);
            foreach (var kvp in testMap)
            {
                Assert.True(deserializedMap.TryGetValue(kvp.Key, out var value));
                Assert.Equal(kvp.Value, value);
            }
        }

        [Fact]
        public void TestTimezoneMap_EmptyMap_RoundTrips()
        {
            var testMap = new SortedDictionary<long, string[]>();

            using var memoryStream = new MemoryStream();
            BuildPrefixMapFromBin.WriteTimezoneMap(memoryStream, testMap);
            memoryStream.Position = 0;

            var deserializedMap = BuildPrefixMapFromBin.ReadTimezoneMap(memoryStream);
            Assert.Empty(deserializedMap);
        }

        [Fact]
        public void TestTimezoneMap_InvalidMagic_ThrowsInvalidDataException()
        {
            using var memoryStream = new MemoryStream();
            using (var writer = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(0x12345678);
            }

            memoryStream.Position = 0;
            var ex = Assert.Throws<InvalidDataException>(() => BuildPrefixMapFromBin.ReadTimezoneMap(memoryStream));
            Assert.Contains("Unexpected timezone-map magic", ex.Message);
        }

        [Fact]
        public void TestTimezoneMap_WrongVersion_ThrowsInvalidDataException()
        {
            using var memoryStream = new MemoryStream();
            using (var writer = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(BuildPrefixMapFromBin.TimezoneMapMagic);
                writer.Write((byte)(BuildPrefixMapFromBin.FormatVersion + 1));
            }

            memoryStream.Position = 0;
            var ex = Assert.Throws<InvalidDataException>(() => BuildPrefixMapFromBin.ReadTimezoneMap(memoryStream));
            Assert.Contains("Unsupported timezone-map version", ex.Message);
        }

        [Fact]
        public void ShippedTimezoneMapReadsTheSameIntoALookupTable()
        {
            var bytes = Decompress(typeof(PhoneNumberUtil).Assembly, "PhoneNumbers.timezones.map_data.bin");

            var expected = BuildPrefixMapFromBin.ReadTimezoneMap(new MemoryStream(bytes));
            var actual = BuildPrefixMapFromBin.ReadTimezoneLookup(new MemoryStream(bytes));

            Assert.NotEmpty(expected);
            Assert.Equal(expected.Count, actual.Count);
            foreach (var entry in expected)
                Assert.Equal(entry.Value, actual[entry.Key]);
        }

        [Fact]
        public void TimezoneLookupKeepsZoneListsThatStartTheSameApart()
        {
            var map = new SortedDictionary<long, string[]>
            {
                { 1, new[] { "A/B" } },
                { 2, new[] { "A/B", "A/C" } },
                { 3, new[] { "A/B" } },
                { 4, new[] { "A/BC" } },
                { 5, new[] { "A/BC" } },
                { 6, Array.Empty<string>() },
                { 7, new[] { "" } }
            };
            using var stream = new MemoryStream();
            BuildPrefixMapFromBin.WriteTimezoneMap(stream, map);
            stream.Position = 0;

            var lookup = BuildPrefixMapFromBin.ReadTimezoneLookup(stream);

            Assert.Equal(map.Count, lookup.Count);
            foreach (var entry in map)
                Assert.Equal(entry.Value, lookup[entry.Key]);
        }

        [Fact]
        public void TimezoneMapLargerThanTheReadBufferReadsTheSameIntoALookupTable()
        {
            var map = new SortedDictionary<long, string[]>();
            for (var i = 1; i <= 20000; i++)
                map[i] = new[] { "Area/Zone_" + i.ToString(CultureInfo.InvariantCulture) };
            using var stream = new MemoryStream();
            BuildPrefixMapFromBin.WriteTimezoneMap(stream, map);
            Assert.True(stream.Length > 2 * 128 * 1024);
            stream.Position = 0;

            var lookup = BuildPrefixMapFromBin.ReadTimezoneLookup(stream);

            Assert.Equal(map.Count, lookup.Count);
            foreach (var entry in map)
                Assert.Equal(entry.Value, lookup[entry.Key]);
        }

        [Fact]
        public void TruncatedTimezoneMapThrowsInvalidDataException()
        {
            using var stream = new MemoryStream();
            BuildPrefixMapFromBin.WriteTimezoneMap(stream, new SortedDictionary<long, string[]>
            {
                { 41, new[] { "Europe/Zurich", "Europe/Vaduz" } }, { 4122, new[] { "Europe/Zurich" } }
            });
            var bytes = stream.ToArray();

            for (var length = 0; length < bytes.Length; length++)
            {
                using var truncated = new MemoryStream(bytes, 0, length);
                Assert.Throws<InvalidDataException>(() => BuildPrefixMapFromBin.ReadTimezoneLookup(truncated));
            }
        }

        [Fact]
        public void TestLocaleNames_WriteAndRead_VerifiesIntegrity()
        {
            var testMap = new SortedDictionary<string, string>
            {
                { "aa", "United States" },
                { "en", "*aa" },
                { "zh", "美国" }
            };

            using var memoryStream = new MemoryStream();
            BuildPrefixMapFromBin.WriteLocaleNames(memoryStream, testMap);

            memoryStream.Position = 0;

            var deserializedMap = BuildPrefixMapFromBin.ReadLocaleNames(memoryStream);

            Assert.Equal(testMap.Count, deserializedMap.Count);
            foreach (var kvp in testMap)
            {
                Assert.True(deserializedMap.TryGetValue(kvp.Key, out var deserializedValue));
                Assert.Equal(kvp.Value, deserializedValue);
            }
        }

        [Fact]
        public void TestLocaleNames_EmptyMap_RoundTrips()
        {
            var testMap = new SortedDictionary<string, string>();

            using var memoryStream = new MemoryStream();
            BuildPrefixMapFromBin.WriteLocaleNames(memoryStream, testMap);

            memoryStream.Position = 0;

            Assert.Empty(BuildPrefixMapFromBin.ReadLocaleNames(memoryStream));
        }

        [Fact]
        public void TestLocaleNames_InvalidMagic_ThrowsInvalidDataException()
        {
            using var memoryStream = new MemoryStream();
            using (var writer = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(0x12345678);
            }

            memoryStream.Position = 0;
            var ex = Assert.Throws<InvalidDataException>(() => BuildPrefixMapFromBin.ReadLocaleNames(memoryStream));
            Assert.Contains("Unexpected locale-names magic", ex.Message);
        }

        [Fact]
        public void TestLocaleNames_WrongVersion_ThrowsInvalidDataException()
        {
            using var memoryStream = new MemoryStream();
            using (var writer = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(BuildPrefixMapFromBin.LocaleNamesMagic);
                writer.Write((byte)(BuildPrefixMapFromBin.FormatVersion + 1));
            }

            memoryStream.Position = 0;
            var ex = Assert.Throws<InvalidDataException>(() => BuildPrefixMapFromBin.ReadLocaleNames(memoryStream));
            Assert.Contains("Unsupported locale-names version", ex.Message);
        }
    }
}
