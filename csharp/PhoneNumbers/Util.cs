/*
 * Copyright (C) 2011 Patrick Mezard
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
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

[assembly: InternalsVisibleTo("PhoneNumbers.Test")]
[assembly: InternalsVisibleTo("PhoneNumbers.MetadataBuilder")]
[assembly: InternalsVisibleTo("PhoneNumbers.PerformanceTest")]

namespace PhoneNumbers
{
    internal class EnumerableFromConstructor<T> : IEnumerable<T>
    {
        private readonly Func<IEnumerator<T>> fn;

        public EnumerableFromConstructor(Func<IEnumerator<T>> fn)
        {
            this.fn = fn;
        }

        public IEnumerator<T> GetEnumerator()
        {
            return fn();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return fn();
        }
    }

    internal static class StringBuilderExtensions
    {
        // StringBuilder.Append(int) formats with the current culture, so a negative value picks up
        // that culture's minus sign: U+061C U+002D under ar-SA, U+2212 under sv-SE. Java's
        // StringBuilder.append(int) is locale-independent, and the country calling code of a
        // number that was never validated can be negative.
        internal static StringBuilder AppendInvariant(this StringBuilder builder, int value)
#if !NETSTANDARD2_0
            => builder.Append(CultureInfo.InvariantCulture, $"{value}");
#else
            => builder.Append(value.ToString(CultureInfo.InvariantCulture));
#endif
    }
}
