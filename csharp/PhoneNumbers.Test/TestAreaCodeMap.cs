/*
 * Copyright (C) 2011 Google Inc.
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

using System.Collections.Generic;
using System.Globalization;
using Xunit;

namespace PhoneNumbers.Test
{
    /// <summary>
    /// Unittests for AreaCodeMap.java
    /// </summary>
    /// <remarks>Author: Shaopeng Jia</remarks>
    [Collection("TestMetadataTestCase")]
    public class TestAreaCodeMap
    {
        private readonly AreaCodeMap areaCodeMapForUS = new AreaCodeMap();
        private readonly AreaCodeMap areaCodeMapForIT = new AreaCodeMap();

        public TestAreaCodeMap()
        {
            var sortedMap = new SortedDictionary<int, string>
            {
                [1212] = "New York",
                [1480] = "Arizona",
                [1650] = "California",
                [1907] = "Alaska",
                [1201664] = "Westwood, NJ",
                [1480893] = "Phoenix, AZ",
                [1501372] = "Little Rock, AR",
                [1626308] = "Alhambra, CA",
                [1650345] = "San Mateo, CA",
                [1867993] = "Dawson, YT",
                [1972480] = "Richardson, TX"
            };
            areaCodeMapForUS.ReadAreaCodeMap(sortedMap);

            sortedMap = new SortedDictionary<int, string>
            {
                [3902] = "Milan",
                [3906] = "Rome",
                [39010] = "Genoa",
                [390131] = "Alessandria",
                [390321] = "Novara",
                [390975] = "Potenza"
            };
            areaCodeMapForIT.ReadAreaCodeMap(sortedMap);
        }

        private static SortedDictionary<int, string> CreateDefaultStorageMapCandidate()
        {
            // Make the area codes bigger to store them using integer.
            var sortedMap = new SortedDictionary<int, string>
            {
                [121212345] = "New York",
                [148034434] = "Arizona"
            };
            return sortedMap;
        }

        private static SortedDictionary<int, string> CreateFlyweightStorageMapCandidate()
        {
            var sortedMap = new SortedDictionary<int, string>
            {
                [1212] = "New York",
                [1213] = "New York",
                [1214] = "New York",
                [1480] = "Arizona"
            };
            return sortedMap;
        }

        [Fact]
        public void TestGetSmallerMapStorageChoosesDefaultImpl()
        {
            var mapStorage =
                new AreaCodeMap().GetSmallerMapStorage(CreateDefaultStorageMapCandidate());
            Assert.False(mapStorage.GetType() == typeof(FlyweightMapStorage));
        }

        [Fact]
        public void TestGetSmallerMapStorageChoosesFlyweightImpl()
        {
            var mapStorage =
                new AreaCodeMap().GetSmallerMapStorage(CreateFlyweightStorageMapCandidate());
            Assert.True(mapStorage.GetType() == typeof(FlyweightMapStorage));
        }

        [Fact]
        public void TestFlyweightStorageRoundTripsShortSizedPrefixes()
        {
            var mapStorage = new FlyweightMapStorage();
            mapStorage.ReadFromSortedMap(CreateFlyweightStorageMapCandidate());

            Assert.Equal("1212|New York\n1213|New York\n1214|New York\n1480|Arizona\n",
                mapStorage.ToString());
        }

        [Fact]
        public void TestFlyweightStorageRoundTripsIntSizedPrefixes()
        {
            // Prefixes past short range, so the buffer stores them as 32-bit words rather than 16.
            var sortedMap = new SortedDictionary<int, string>
            {
                [121212345] = "New York",
                [121212346] = "New York",
                [148034434] = "Arizona",
                [148034435] = "Arizona"
            };

            var mapStorage = new FlyweightMapStorage();
            mapStorage.ReadFromSortedMap(sortedMap);

            Assert.Equal(
                "121212345|New York\n121212346|New York\n148034434|Arizona\n148034435|Arizona\n",
                mapStorage.ToString());
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("tr-TR")]
        public void TestFlyweightStoragePreservesDistinctUnicodeDescriptions(string cultureName)
        {
            var originalCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                // Java's TreeSet and binary search compare UTF-16 code units, so even
                // linguistically equivalent names must retain their exact descriptions.
                var descriptions = new[] { "Qu\u00e9bec", "Que\u0301bec", "Quebec", "Que\u00adbec" };
                var sortedMap = new SortedDictionary<int, string>();
                for (var i = 0; i < 16; i++)
                    sortedMap[1200 + i] = descriptions[i % descriptions.Length];

                var map = new AreaCodeMap();
                map.ReadAreaCodeMap(sortedMap);
                Assert.IsType<FlyweightMapStorage>(map.GetAreaCodeMapStorage());
                for (var i = 0; i < 16; i++)
                {
                    Assert.Equal(descriptions[i % descriptions.Length],
                        map.GetAreaCodeMapStorage().GetDescription(i));
                    var number = new PhoneNumber.Builder().SetCountryCode(1)
                        .SetNationalNumber((ulong)(200 + i) * 10000000).Build();
                    Assert.Equal(descriptions[i % descriptions.Length], map.Lookup(number));
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        }

        [Fact]
        public void TestGetSmallerMapStorageChoosesDefaultImpl_ShouldImplementToStringWithTheRightFormat()
        {
            var mapStorage = new AreaCodeMap().GetSmallerMapStorage(CreateDefaultStorageMapCandidate());

            var result = mapStorage.ToString();

            Assert.Equal("121212345|New York\n148034434|Arizona\n", result);
        }

        [Fact]
        public void TestLookupInvalidNumber_US()
        {
            // central office code cannot start with 1.
            var number = new PhoneNumber.Builder().SetCountryCode(1).SetNationalNumber(2121234567L).Build();
            Assert.Equal("New York", areaCodeMapForUS.Lookup(number));
        }

        [Fact]
        public void TestLookupNumber_NJ()
        {
            var number = new PhoneNumber.Builder().SetCountryCode(1).SetNationalNumber(2016641234L).Build();
            Assert.Equal("Westwood, NJ", areaCodeMapForUS.Lookup(number));
        }

        [Fact]
        public void TestLookupNumber_NY()
        {
            var number = new PhoneNumber.Builder().SetCountryCode(1).SetNationalNumber(2126641234L).Build();
            Assert.Equal("New York", areaCodeMapForUS.Lookup(number));
        }

        [Fact]
        public void TestLookupNumber_CA_1()
        {
            var number = new PhoneNumber.Builder().SetCountryCode(1).SetNationalNumber(6503451234L).Build();
            Assert.Equal("San Mateo, CA", areaCodeMapForUS.Lookup(number));
        }

        [Fact]
        public void TestLookupNumber_CA_2()
        {
            var number = new PhoneNumber.Builder().SetCountryCode(1).SetNationalNumber(6502531234L).Build();
            Assert.Equal("California", areaCodeMapForUS.Lookup(number));
        }

        [Fact]
        public void TestLookupNumberFound_TX()
        {
            var number = new PhoneNumber.Builder().SetCountryCode(1).SetNationalNumber(9724801234L).Build();
            Assert.Equal("Richardson, TX", areaCodeMapForUS.Lookup(number));
        }

        [Fact]
        public void TestLookupNumberNotFound_TX()
        {
            var number = new PhoneNumber.Builder().SetCountryCode(1).SetNationalNumber(9724811234L).Build();
            Assert.Null(areaCodeMapForUS.Lookup(number));
        }

        [Fact]
        public void TestLookupNumber_CH()
        {
            var number = new PhoneNumber.Builder().SetCountryCode(41).SetNationalNumber(446681300L).Build();
            Assert.Null(areaCodeMapForUS.Lookup(number));
        }

        [Fact]
        public void TestLookupNumber_IT()
        {
            var number = new PhoneNumber.Builder().SetCountryCode(39).SetNationalNumber(212345678L).SetNumberOfLeadingZeros(1)
                .Build();
            Assert.Equal("Milan", areaCodeMapForIT.Lookup(number));

            number = new PhoneNumber.Builder().SetCountryCode(39).SetNationalNumber(612345678L).SetNumberOfLeadingZeros(1)
                .Build();
            Assert.Equal("Rome", areaCodeMapForIT.Lookup(number));

            number = new PhoneNumber.Builder().SetCountryCode(39).SetNationalNumber(3211234L).SetNumberOfLeadingZeros(1)
                .Build();
            Assert.Equal("Novara", areaCodeMapForIT.Lookup(number));

            // A mobile number
            number = new PhoneNumber.Builder().SetCountryCode(39).SetNationalNumber(321123456L).ClearNumberOfLeadingZeros()
                .Build();
            Assert.Null(areaCodeMapForIT.Lookup(number));

            // An invalid number (too short)
            number = new PhoneNumber.Builder().SetCountryCode(39).SetNationalNumber(321123L).SetNumberOfLeadingZeros(1)
                .Build();
            Assert.Equal("Novara", areaCodeMapForIT.Lookup(number));
        }

        /// <summary>
        /// The prefix to look up is worked out arithmetically for ordinary numbers. It has to be the
        /// same integer the original route produced by joining the calling code to the national
        /// significant number and parsing the result.
        /// </summary>
        [Fact]
        public void TestPrefixToLookUpMatchesJoiningTheDigits()
        {
            var util = PhoneNumberUtil.GetInstance();
            var cases = new (int CountryCode, ulong NationalNumber, int LeadingZeros)[]
            {
                (1, 6502530000UL, 0),
                (39, 236618300UL, 1),
                (39, 321123UL, 1),
                (39, 0UL, 3),
                (44, 0UL, 0),
                (800, 12345678UL, 0),
                (998, 999999999999999UL, 0), // 18 digits in all: the longest the arithmetic handles
                (1, 12345678901234567UL, 0), // 18 digits in all
                (1, 1UL, 10),
                (0, 6502530000UL, 0), // no calling code: takes the original route
                (1, 1UL, 11), // more leading zeros than are ever written: takes the original route
                (1, 123456789012345678UL, 0), // 19 digits in all: takes the original route
            };

            foreach (var (countryCode, nationalNumber, leadingZeros) in cases)
            {
                var number = new PhoneNumber.Builder().SetCountryCode(countryCode).SetNationalNumber(nationalNumber)
                    .SetNumberOfLeadingZeros(leadingZeros).Build();
                var joined = long.Parse(
                    countryCode.ToString(CultureInfo.InvariantCulture) + util.GetNationalSignificantNumber(number),
                    CultureInfo.InvariantCulture);

                Assert.Equal(joined, AreaCodeMap.GetPrefixToLookUp(number, util));
            }
        }

        [Fact]
        public void TestPrefixToLookUpStillOverflowsWhereJoiningTheDigitsDid()
        {
            var number = new PhoneNumber.Builder().SetCountryCode(998).SetNationalNumber(ulong.MaxValue).Build();

            Assert.Throws<System.OverflowException>(
                () => AreaCodeMap.GetPrefixToLookUp(number, PhoneNumberUtil.GetInstance()));
        }
    }
}