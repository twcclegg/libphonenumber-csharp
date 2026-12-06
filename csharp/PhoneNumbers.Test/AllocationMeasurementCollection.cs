using Xunit;

namespace PhoneNumbers.Test
{
    /// <summary>
    /// xunit collection for tests that count the bytes one call allocates on the calling thread.
    /// </summary>
    /// <remarks>
    /// The metadata-pattern <see cref="System.Text.RegularExpressions.Regex"/> instances are shared
    /// process-wide, and each one keeps a single cached runner. A thread that finds the runner
    /// already taken by another thread allocates a new one (hundreds of bytes or more), and that
    /// allocation lands on its own <see cref="System.GC.GetAllocatedBytesForCurrentThread"/> count.
    /// Any test class running in parallel that touches the same patterns can therefore push a
    /// measured call over its budget. For example, every number with calling code +1 is resolved
    /// through the US pattern among others. With parallelization disabled, xunit runs this
    /// collection on its own, after every parallel collection has finished, so the patterns are
    /// uncontended while it measures.
    /// </remarks>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class AllocationMeasurementCollection
    {
        public const string Name = "AllocationMeasurement";
    }
}
