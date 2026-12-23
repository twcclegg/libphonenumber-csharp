using Xunit;

namespace PhoneNumbers.Test
{
    /// <summary>
    /// xunit collection for tests that replace <see cref="MetadataManager"/>'s process-wide
    /// metadata loader.
    /// </summary>
    /// <remarks>
    /// <see cref="MetadataManager"/> holds its supplementary metadata sources (alternate formats and
    /// short-number metadata) in static fields, and every <see cref="ShortNumberInfo"/> and
    /// <see cref="PhoneNumberMatcher"/> call in the assembly reads through them. A test that swaps
    /// the loader would otherwise race the classes running in parallel with it: they would read the
    /// swapped-in loader's data (or none) for as long as it is installed. With parallelization
    /// disabled, xunit runs this collection on its own, after every parallel collection has
    /// finished, so nothing else observes the swap.
    /// </remarks>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class MetadataManagerGlobalStateCollection
    {
        public const string Name = "MetadataManagerGlobalState";
    }
}
