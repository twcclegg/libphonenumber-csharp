#nullable disable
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
using System.ComponentModel;
using System.Globalization;

namespace PhoneNumbers
{
    /// <summary>
    /// A utility that maps phone number prefixes to a string describing the geographical area the prefix
    /// covers.
    /// </summary>
    /// <remarks>Author: Shaopeng Jia</remarks>
    // Implementation detail: prefix -> description lookup behind the geocoder, carrier and
    // timezone mappers. Public only because the port mirrored Java's class layout, not
    // because callers are meant to reach it; hidden from IntelliSense and from the
    // generated API reference.
    [EditorBrowsable(EditorBrowsableState.Never)]
    public class AreaCodeMap
    {
        private readonly PhoneNumberUtil phoneUtil = PhoneNumberUtil.GetInstance();

        private AreaCodeMapStorageStrategy areaCodeMapStorage;

        public AreaCodeMapStorageStrategy GetAreaCodeMapStorage() => areaCodeMapStorage;

        /// <summary>
        /// Gets the size of the provided area code map storage. The map storage passed-in will be filled
        /// as a result.
        /// </summary>
        /// <param name="mapStorage"></param>
        /// <param name="areaCodeMap"></param>
        /// <returns></returns>
        private static int GetSizeOfAreaCodeMapStorage(AreaCodeMapStorageStrategy mapStorage,
            SortedDictionary<int, string> areaCodeMap)
        {
            mapStorage.ReadFromSortedMap(areaCodeMap);
            return mapStorage.GetStorageSize();
        }

        private static AreaCodeMapStorageStrategy CreateDefaultMapStorage()
        {
            return new DefaultMapStorage();
        }

        private static AreaCodeMapStorageStrategy CreateFlyweightMapStorage()
        {
            return new FlyweightMapStorage();
        }

        /// <summary>
        /// Gets the smaller area code map storage strategy according to the provided area code map. It
        /// actually uses (outputs the data to a stream) both strategies and retains the best one which
        /// make this method quite expensive.
        /// <!-- @VisibleForTesting -->
        /// </summary>
        /// <param name="areaCodeMap"></param>
        /// <returns></returns>
        public AreaCodeMapStorageStrategy GetSmallerMapStorage(SortedDictionary<int, string> areaCodeMap)
        {
            var flyweightMapStorage = CreateFlyweightMapStorage();
            var sizeOfFlyweightMapStorage = GetSizeOfAreaCodeMapStorage(flyweightMapStorage, areaCodeMap);

            var defaultMapStorage = CreateDefaultMapStorage();
            var sizeOfDefaultMapStorage = GetSizeOfAreaCodeMapStorage(defaultMapStorage, areaCodeMap);

            return sizeOfFlyweightMapStorage < sizeOfDefaultMapStorage
                ? flyweightMapStorage : defaultMapStorage;
        }

        /// <summary>
        /// Creates an <see cref="AreaCodeMap"/> initialized with sortedAreaCodeMap.  Note that the
        /// underlying implementation of this method is expensive thus should not be called by
        /// time-critical applications.
        /// </summary>
        /// <param name="sortedAreaCodeMap">A map from phone number prefixes to descriptions of corresponding
        /// geographical areas, sorted in ascending order of the phone number prefixes as integers.</param>
        public void ReadAreaCodeMap(SortedDictionary<int, string> sortedAreaCodeMap)
        {
            areaCodeMapStorage = GetSmallerMapStorage(sortedAreaCodeMap);
        }

        /// <summary>
        /// Returns the description of the geographical area the number corresponds to. This method
        /// distinguishes the case of an invalid prefix and a prefix for which the name is not available in
        /// the current language. If the description is not available in the current language an empty
        /// string is returned. If no description was found for the provided number, null is returned.
        /// </summary>
        /// <param name="number">The phone number to look up.</param>
        /// <returns>The description of the geographical area.</returns>
        public string Lookup(PhoneNumber number)
        {
            var numOfEntries = areaCodeMapStorage.GetNumOfEntries();
            if (numOfEntries == 0)
            {
                return null;
            }
            var phonePrefix = GetPrefixToLookUp(number, phoneUtil);
            var currentIndex = numOfEntries - 1;
            var currentSetOfLengths = areaCodeMapStorage.GetPossibleLengths();
            var length = currentSetOfLengths.Count;
            while (length > 0)
            {
                var possibleLength = currentSetOfLengths[length - 1];
                // Truncating to the leading possibleLength digits is division, not a round trip
                // through ToString/Substring/Parse - this runs once per distinct possible length.
                var digits = CountDigits(phonePrefix);
                if (digits > possibleLength)
                {
                    phonePrefix /= PowersOfTen[digits - possibleLength];
                }
                currentIndex = BinarySearch(0, currentIndex, phonePrefix);
                if (currentIndex < 0)
                {
                    return null;
                }
                var currentPrefix = areaCodeMapStorage.GetPrefix(currentIndex);
                if (phonePrefix == currentPrefix)
                {
                    return areaCodeMapStorage.GetDescription(currentIndex);
                }
                while (length > 0 && currentSetOfLengths[length - 1] >= possibleLength)
                    length--;
            }
            return null;
        }

        /// <summary>
        /// The country calling code followed by the national significant number, as one integer.
        /// For an ordinary number this is arithmetic. Anything else (no calling code, an out-of-range
        /// count of leading zeros, more digits than are known to fit) takes the original route through
        /// a string, so those inputs keep doing exactly what they did, exceptions included.
        /// </summary>
        internal static long GetPrefixToLookUp(PhoneNumber number, PhoneNumberUtil phoneUtil)
        {
            var countryCode = number.CountryCode;
            var leadingZeros = number.NumberOfLeadingZeros;
            if (countryCode > 0 && (uint)leadingZeros <= 10)
            {
                var nationalNumber = number.NationalNumber;
                // Leading zeros add digits to the national significant number but not to its value.
                var nationalDigits = leadingZeros;
                var n = nationalNumber;
                do nationalDigits++; while ((n /= 10) != 0);
                if (CountDigits(countryCode) + nationalDigits <= 18)
                    return countryCode * PowersOfTen[nationalDigits] + (long)nationalNumber;
            }

            return long.Parse(
                string.Concat(countryCode.ToString(CultureInfo.InvariantCulture),
                    phoneUtil.GetNationalSignificantNumber(number)),
                CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Indexed by the number of digits to drop. A long holds at most 19 digits, so dropping more
        /// than 18 is not reachable from a prefix that has at least one digit left.
        /// </summary>
        private static readonly long[] PowersOfTen =
        {
            1L, 10L, 100L, 1000L, 10000L, 100000L, 1000000L, 10000000L, 100000000L, 1000000000L,
            10000000000L, 100000000000L, 1000000000000L, 10000000000000L, 100000000000000L,
            1000000000000000L, 10000000000000000L, 100000000000000000L, 1000000000000000000L
        };

        /// <summary>
        /// Number of decimal digits in <paramref name="value"/>, which is always positive here since
        /// it is built from a country calling code followed by the national significant number.
        /// </summary>
        private static int CountDigits(long value)
        {
            var digits = 1;
            while (value >= 10)
            {
                value /= 10;
                digits++;
            }
            return digits;
        }

        /// <summary>
        /// Does a binary search for value in the provided array from start to end
        /// (inclusive). Returns the position if value is found; otherwise, returns the
        /// position which has the largest value that is less than value. This means if
        /// value is the smallest, -1 will be returned.
        /// </summary>
        /// <param name="start"></param>
        /// <param name="end"></param>
        /// <param name="value"></param>
        /// <returns></returns>
        private int BinarySearch(int start, int end, long value)
        {
            var current = 0;
            while (start <= end)
            {
                current = (start + end) / 2;
                var currentValue = areaCodeMapStorage.GetPrefix(current);
                if (currentValue == value)
                {
                    return current;
                }
                if (currentValue > value)
                {
                    current--;
                    end = current;
                }
                else
                {
                    start = current + 1;
                }
            }
            return current;
        }

        /// <summary>
        /// Dumps the mappings contained in the area code map.
        /// </summary>
        /// <returns></returns>
        public override string ToString() => areaCodeMapStorage.ToString();
    }
}
