/*
 * Copyright (C) 2012 The Libphonenumber Authors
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

#nullable enable
using System;
using System.Collections.Concurrent;
using System.IO;
using Xunit;

namespace PhoneNumbers.Test
{
    /// <summary>
    /// Some basic tests to check that the phone number metadata can be correctly loaded.
    /// </summary>
    /// <remarks>
    /// <see cref="SetMetadataLoader_RoutesLookupsThroughCustomLoader"/> installs a fake loader in
    /// <see cref="MetadataManager"/>'s static state for the length of the test. Every
    /// <see cref="ShortNumberInfo"/> and <see cref="PhoneNumberMatcher"/> call in the assembly reads
    /// through that state, so this class runs in the non-parallel
    /// <see cref="MetadataManagerGlobalStateCollection"/>: no other test can see the fake, and none
    /// can call into it while the test inspects what it recorded.
    /// <para/>Author: Lara Rennie
    /// </remarks>
    [Collection(MetadataManagerGlobalStateCollection.Name)]
    public class TestMedataManager
    {
        [Fact]
        public void TestAlternateFormatsContainsData()
        {
            // We should have some data for Germany.
            var germanyAlternateFormats = MetadataManager.GetAlternateFormatsForCountry(49);
            Assert.NotNull(germanyAlternateFormats);
            Assert.True(germanyAlternateFormats.NumberFormatList.Count > 0);
        }

        [Fact]
        public void TestAlternateFormatsFailsGracefully()
        {
            var noAlternateFormats = MetadataManager.GetAlternateFormatsForCountry(999);
            Assert.Null(noAlternateFormats);
        }

        /// <summary>
        /// Smoke test for <see cref="MetadataManager.SetMetadataLoader"/>: after swapping in a
        /// loader that records lookup attempts, GetAlternateFormatsForCountry should route through
        /// it. Verifies the static config knob is wired up; restores the default loader on exit so
        /// other tests in this assembly continue to see real metadata.
        /// </summary>
        // IMetadataLoader/EmbeddedResourceMetadataLoader/SetMetadataLoader are Obsolete for external
        // callers only; this test exercises them directly as this project's own internal API.
        // The Obsolete message names no replacement — the member is slated to become internal, not
        // to be superseded — so there is nothing for these calls to migrate to, and covering the
        // deprecated entry point is exactly what the two tests below are for. CodeQL's
        // cs/call-to-obsolete-method still reports them; dismiss those alerts rather than
        // rewriting the tests away from the API under test.
#pragma warning disable CS0618
        [Fact]
        public void SetMetadataLoader_RoutesLookupsThroughCustomLoader()
        {
            var fake = new RecordingLoader();
            MetadataManager.SetMetadataLoader(fake);
            try
            {
                // 49 = Germany; previously cached values from earlier tests live in the OLD source
                // and are not re-cached here, so a fresh lookup must hit the new loader. Ask for a
                // calling code we know is non-geo for the alternate-formats source.
                var result = MetadataManager.GetAlternateFormatsForCountry(49);
                Assert.Null(result); // RecordingLoader returns null for everything.
                Assert.Contains("PhoneNumberAlternateFormats_49", fake.RequestedFiles);
            }
            finally
            {
                // Reset back to the default so the assembly's other tests still work.
                MetadataManager.SetMetadataLoader(new EmbeddedResourceMetadataLoader());
            }
        }

        /// <summary>
        /// The alternate-formats source caches every key it is asked for, misses included, so a
        /// public lookup taking any int could grow it without bound. Only 1-999 can be a calling code.
        /// </summary>
        [Fact]
        public void GetAlternateFormatsForCountry_NeverLooksUpImpossibleCallingCodes()
        {
            var fake = new RecordingLoader();
            MetadataManager.SetMetadataLoader(fake);
            try
            {
                foreach (var code in new[] { int.MinValue, -1, 0, 1_000, 12_345, int.MaxValue })
                    Assert.Null(MetadataManager.GetAlternateFormatsForCountry(code));
                MetadataManager.GetAlternateFormatsForCountry(1);
                MetadataManager.GetAlternateFormatsForCountry(999);

                // Other test classes may look up real calling codes through the loader meanwhile,
                // so assert on what was asked for rather than on an exact list.
                var requested = fake.RequestedFiles.ToArray();
                Assert.Contains("PhoneNumberAlternateFormats_1", requested);
                Assert.Contains("PhoneNumberAlternateFormats_999", requested);
                Assert.All(requested, f => Assert.Matches("^PhoneNumberAlternateFormats_[1-9][0-9]{0,2}$", f));
            }
            finally
            {
                MetadataManager.SetMetadataLoader(new EmbeddedResourceMetadataLoader());
            }
        }

        [Fact]
        public void SetMetadataLoader_RejectsNull()
        {
            Assert.Throws<ArgumentNullException>(() => MetadataManager.SetMetadataLoader(null!));
        }

        // Records into a concurrent collection so that a lookup arriving from another thread can
        // never invalidate the enumeration in the assertion above, even if the collection guarding
        // this class is ever loosened.
        private sealed class RecordingLoader : IMetadataLoader
        {
            public ConcurrentQueue<string> RequestedFiles { get; } = new();
            public Stream? LoadMetadata(string fileName)
            {
                RequestedFiles.Enqueue(fileName);
                return null;
            }
        }
#pragma warning restore CS0618
    }
}
