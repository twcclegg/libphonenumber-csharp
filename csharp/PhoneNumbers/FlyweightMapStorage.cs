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

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace PhoneNumbers
{
    /// <summary>
    /// Flyweight area code map storage strategy that uses a table to store unique strings and shorts to
    /// store the prefix and description indexes when possible. It is particularly space-efficient when
    /// the provided area code map contains a lot of description redundant descriptions.
    /// </summary>
    /// <remarks>Author: Philippe Liard</remarks>
    // Implementation detail: AreaCodeMap storage strategy. Public only because the port
    // mirrored Java's class layout, not because callers are meant to reach it; hidden from
    // IntelliSense and from the generated API reference.
    [EditorBrowsable(EditorBrowsableState.Never)]
    public class FlyweightMapStorage : AreaCodeMapStorageStrategy
    {
        // For each phone number prefix, the index of its description in the pool.
        private WordArray descriptionIndexes;

        // Sorted string array of unique description strings.
        private string[] descriptionPool;

        private WordArray phoneNumberPrefixes;

        /// <summary>
        /// Creates a storage with the same content as <see cref="ReadFromSortedMap"/> would give it.
        /// </summary>
        internal static FlyweightMapStorage FromData(AreaCodeMapData data)
        {
            var storage = new FlyweightMapStorage
            {
                NumOfEntries = data.Prefixes.Length,
                phoneNumberPrefixes = NarrowIfPossible(data.Prefixes),
                descriptionIndexes = data.DescriptionIndexes,
                descriptionPool = data.DescriptionPool
            };
            storage.SetPossibleLengths(data.Prefixes);
            return storage;
        }

        private static WordArray NarrowIfPossible(int[] sortedPrefixes)
        {
            if (sortedPrefixes.Length == 0 || !WordArray.FitsInShort(sortedPrefixes[sortedPrefixes.Length - 1]))
                return new WordArray(sortedPrefixes);
            var shorts = new short[sortedPrefixes.Length];
            for (var i = 0; i < shorts.Length; i++)
                shorts[i] = (short)sortedPrefixes[i];
            return new WordArray(shorts);
        }

        public override int GetPrefix(int index) => phoneNumberPrefixes[index];

        public override int GetStorageSize() =>
            phoneNumberPrefixes.SizeInBytes + descriptionIndexes.SizeInBytes + descriptionPool.Sum(d => d.Length);

        /// <summary>
        /// This implementation returns the same string (same identity) when called for multiple indexes
        /// corresponding to prefixes that have the same description.
        /// </summary>
        public override string GetDescription(int index) => descriptionPool[descriptionIndexes[index]];

        public override void ReadFromSortedMap(SortedDictionary<int, string> areaCodeMap)
        {
            var descriptionsSet = new HashSet<string>();
            NumOfEntries = areaCodeMap.Count;
            phoneNumberPrefixes = WordArray.Create(NumOfEntries, areaCodeMap.Keys.Last());

            // Fill the phone number prefixes, the set of possible lengths of prefixes and the
            // description set.
            var index = 0;
            var possibleLengthsSet = new HashSet<int>();
            foreach (var entry in areaCodeMap)
            {
                var prefix = entry.Key;
                phoneNumberPrefixes[index] = prefix;
                var lengthOfPrefixRef = (int) Math.Log10(prefix) + 1;
                possibleLengthsSet.Add(lengthOfPrefixRef);
                descriptionsSet.Add(entry.Value);
                index++;
            }
            PossibleLengths.Clear();
            PossibleLengths.AddRange(possibleLengthsSet);
            PossibleLengths.Sort();
            CreateDescriptionPool(descriptionsSet, areaCodeMap);
        }

        /// <summary>
        /// Creates the description pool from the provided set of string descriptions and area code map.
        /// </summary>
        private void CreateDescriptionPool(HashSet<string> descriptionsSet, SortedDictionary<int, string> areaCodeMap)
        {
            // Create the description pool.
            descriptionIndexes = WordArray.Create(NumOfEntries, descriptionsSet.Count - 1);
            descriptionPool = descriptionsSet.ToArray();
            // Match Java's String ordering and keep linguistically equivalent names distinct.
            Array.Sort(descriptionPool, StringComparer.Ordinal);

            // Map the phone number prefixes to the descriptions.
            for (var i = 0; i < NumOfEntries; i++)
            {
                var description = areaCodeMap[phoneNumberPrefixes[i]];
                descriptionIndexes[i] = Array.BinarySearch(descriptionPool, description, StringComparer.Ordinal);
            }
        }
    }
}
