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
    /// Default area code map storage strategy that is used for data not containing description
    /// duplications. It is mainly intended to avoid the overhead of the string table management when it
    /// is actually unnecessary (i.e no string duplication).
    /// </summary>
    /// <remarks>Author: Shaopeng Jia</remarks>
    // Implementation detail: AreaCodeMap storage strategy. Public only because the port
    // mirrored Java's class layout, not because callers are meant to reach it; hidden from
    // IntelliSense and from the generated API reference.
    [EditorBrowsable(EditorBrowsableState.Never)]
    public class DefaultMapStorage : AreaCodeMapStorageStrategy
    {
        private int[] phoneNumberPrefixes;
        private string[] descriptions;

        /// <summary>
        /// Creates a storage with the same content as <see cref="ReadFromSortedMap"/> would give it,
        /// except that equal descriptions share one string.
        /// </summary>
        internal static DefaultMapStorage FromData(AreaCodeMapData data)
        {
            var storage = new DefaultMapStorage
            {
                NumOfEntries = data.Prefixes.Length,
                phoneNumberPrefixes = data.Prefixes,
                descriptions = new string[data.Prefixes.Length]
            };
            for (var i = 0; i < storage.descriptions.Length; i++)
                storage.descriptions[i] = data.DescriptionPool[data.DescriptionIndexes[i]];
            storage.SetPossibleLengths(data.Prefixes);
            return storage;
        }

        public override int GetPrefix(int index) => phoneNumberPrefixes[index];

        public override int GetStorageSize() => phoneNumberPrefixes.Length * sizeof(int) + descriptions.Sum(d => d.Length);

        public override string GetDescription(int index) => descriptions[index];

        public override void ReadFromSortedMap(SortedDictionary<int, string> sortedAreaCodeMap)
        {
            NumOfEntries = sortedAreaCodeMap.Count;
            phoneNumberPrefixes = new int[NumOfEntries];
            descriptions = new string[NumOfEntries];
            var index = 0;
            var possibleLengthsSet = new HashSet<int>();
            foreach (var prefix in sortedAreaCodeMap.Keys)
            {
                phoneNumberPrefixes[index] = prefix;
                descriptions[index] = sortedAreaCodeMap[prefix];
                index++;
                var lengthOfPrefix = (int)Math.Log10(prefix) + 1;
                possibleLengthsSet.Add(lengthOfPrefix);
            }
            PossibleLengths.Clear();
            PossibleLengths.AddRange(possibleLengthsSet);
            PossibleLengths.Sort();
        }
    }
}
