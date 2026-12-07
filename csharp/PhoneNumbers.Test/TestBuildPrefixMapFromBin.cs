using System;
using System.Collections.Generic;
using System.IO;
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
                writer.Write((byte)(BuildPrefixMapFromBin.FormatVersion + 1));
            }

            memoryStream.Position = 0;
            var ex = Assert.Throws<InvalidDataException>(() => BuildPrefixMapFromBin.ReadAreaCodeMap(memoryStream));
            Assert.Contains("Unsupported area-code-map version", ex.Message);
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

        // The counts below come from the stream. Each reader used to size an allocation from them
        // directly, so a ten-byte stream could ask for gigabytes, or throw OverflowException /
        // ArgumentOutOfRangeException for a negative count. Every corrupt stream now fails with
        // InvalidDataException, read through a non-seekable stream as the embedded data is.

        [Theory]
        [InlineData(-1)]
        [InlineData(int.MinValue)]
        [InlineData(int.MaxValue)]
        [InlineData(1_000_000_000)]
        public void TestTimezoneMap_CorruptZoneCount_ThrowsInvalidDataException(int zoneCount)
        {
            var bytes = Header(BuildPrefixMapFromBin.TimezoneMapMagic, w =>
            {
                w.Write(1);          // one entry
                w.Write(1650L);      // its prefix
                w.Write(zoneCount);  // and a zone count far beyond the stream
                w.Write("America/Los_Angeles");
            });
            Assert.Throws<InvalidDataException>(
                () => BuildPrefixMapFromBin.ReadTimezoneMap(new NonSeekableStream(bytes)));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(int.MinValue)]
        [InlineData(int.MaxValue)]
        public void TestLocaleNames_CorruptCount_ThrowsInvalidDataException(int count)
        {
            var bytes = Header(BuildPrefixMapFromBin.LocaleNamesMagic, w =>
            {
                w.Write(count);
                w.Write("en");
                w.Write("United States");
            });
            Assert.Throws<InvalidDataException>(
                () => BuildPrefixMapFromBin.ReadLocaleNames(new NonSeekableStream(bytes)));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(int.MaxValue)]
        public void TestAreaCodeMap_CorruptCount_ThrowsInvalidDataException(int count)
        {
            var bytes = Header(BuildPrefixMapFromBin.AreaCodeMapMagic, w =>
            {
                w.Write(count);
                w.Write(1650);
                w.Write("Mountain View, CA");
            });
            Assert.Throws<InvalidDataException>(
                () => BuildPrefixMapFromBin.ReadAreaCodeMap(new NonSeekableStream(bytes)));
        }

        [Fact]
        public void EveryReader_TruncatedStream_ThrowsInvalidDataException()
        {
            var timezones = Serialize(s => BuildPrefixMapFromBin.WriteTimezoneMap(s,
                new SortedDictionary<long, string[]> { [1650] = new[] { "America/Los_Angeles", "Etc/UTC" } }));
            var areaCodes = Serialize(s => BuildPrefixMapFromBin.WriteAreaCodeMap(s,
                new SortedDictionary<int, string> { [1650] = "Mountain View, CA" }));
            var names = Serialize(s => BuildPrefixMapFromBin.WriteLocaleNames(s,
                new SortedDictionary<string, string> { ["en"] = "United States" }));

            // Every cut after the magic and version, which have their own messages.
            for (var length = 5; length < timezones.Length; length++)
                Assert.Throws<InvalidDataException>(() =>
                    BuildPrefixMapFromBin.ReadTimezoneMap(new NonSeekableStream(timezones[..length])));
            for (var length = 5; length < areaCodes.Length; length++)
                Assert.Throws<InvalidDataException>(() =>
                    BuildPrefixMapFromBin.ReadAreaCodeMap(new NonSeekableStream(areaCodes[..length])));
            for (var length = 5; length < names.Length; length++)
                Assert.Throws<InvalidDataException>(() =>
                    BuildPrefixMapFromBin.ReadLocaleNames(new NonSeekableStream(names[..length])));
        }

        [Fact]
        public void TestTimezoneMap_EntryWithManyZones_RoundTrips()
        {
            // More zones than the reader preallocates, so the array has to grow while reading.
            var zones = Enumerable.Range(0, 1_000).Select(i => "Zone/" + i).ToArray();
            var bytes = Serialize(s => BuildPrefixMapFromBin.WriteTimezoneMap(s,
                new SortedDictionary<long, string[]> { [1650] = zones }));

            var read = BuildPrefixMapFromBin.ReadTimezoneMap(new NonSeekableStream(bytes));
            Assert.Equal(zones, read[1650]);
        }

        private static byte[] Header(int magic, Action<BinaryWriter> body)
            => Serialize(s =>
            {
                using var writer = new BinaryWriter(s, Encoding.UTF8, leaveOpen: true);
                writer.Write(magic);
                writer.Write(BuildPrefixMapFromBin.FormatVersion);
                body(writer);
            });

        private static byte[] Serialize(Action<Stream> write)
        {
            using var stream = new MemoryStream();
            write(stream);
            return stream.ToArray();
        }

        /// <summary>The embedded data is read through a GZipStream, which cannot report its length.</summary>
        private sealed class NonSeekableStream(byte[] bytes) : MemoryStream(bytes, writable: false)
        {
            public override bool CanSeek => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }
        }
    }
}
