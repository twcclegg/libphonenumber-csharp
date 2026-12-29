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

namespace PhoneNumbers
{
    /// <summary>
    /// An area code map as <see cref="BuildPrefixMapFromBin"/> decodes it: the arrays the storage
    /// strategies are made of, so that loading one is a matter of taking them over.
    /// </summary>
    internal sealed class AreaCodeMapData
    {
        /// <summary>The phone number prefixes, in ascending order.</summary>
        internal int[] Prefixes { get; set; }

        /// <summary>The distinct descriptions, in ordinal order.</summary>
        internal string[] DescriptionPool { get; set; }

        /// <summary>For each prefix, the position of its description in the pool.</summary>
        internal WordArray DescriptionIndexes { get; set; }

        /// <summary>
        /// Whether <c>FlyweightMapStorage</c> is the smaller strategy for this map, as opposed to
        /// <c>DefaultMapStorage</c>. Decided when the map is written.
        /// </summary>
        internal bool IsFlyweightSmaller { get; set; }
    }

    /// <summary>
    /// A fixed-size array of non-negative integers, held as 16-bit words when they all fit.
    /// </summary>
    internal readonly struct WordArray
    {
        private readonly short[] shorts;
        private readonly int[] ints;

        internal WordArray(short[] values)
        {
            shorts = values;
            ints = null;
        }

        internal WordArray(int[] values)
        {
            shorts = null;
            ints = values;
        }

        /// <summary>Creates an array able to hold values up to <paramref name="maxValue"/>.</summary>
        internal static WordArray Create(int length, int maxValue) =>
            FitsInShort(maxValue) ? new WordArray(new short[length]) : new WordArray(new int[length]);

        internal static bool FitsInShort(int maxValue) => maxValue <= short.MaxValue;

        internal int this[int index]
        {
            get => shorts != null ? shorts[index] : ints[index];
            set
            {
                if (shorts != null)
                    shorts[index] = (short)value;
                else
                    ints[index] = value;
            }
        }

        internal int SizeInBytes => shorts != null ? shorts.Length * sizeof(short) : ints.Length * sizeof(int);
    }
}
