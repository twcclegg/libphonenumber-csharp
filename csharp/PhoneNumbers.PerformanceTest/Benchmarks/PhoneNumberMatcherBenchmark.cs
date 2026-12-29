using System.Text;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;

namespace PhoneNumbers.PerformanceTest.Benchmarks
{
    [MemoryDiagnoser]
    [SimpleJob(RuntimeMoniker.Net10_0)]
    public class PhoneNumberMatcherBenchmark
    {
        // Filler text interleaved between embedded numbers so the matcher has to skip non-number
        // content. Kept short to keep total input length proportional to PhoneNumberCount.
        private const string Filler = " Lorem ipsum dolor sit amet, consectetur adipiscing elit. Call ";

        private PhoneNumberUtil _phoneNumberUtil = null!;
        private string _defaultRegion = null!;
        private string _text = null!;
        private string _textWithStrayDigits = null!;

        [Params(100)]
        public int PhoneNumberCount { get; set; }

        [GlobalSetup]
        public void Setup()
        {
            _phoneNumberUtil = PhoneNumberUtil.GetInstance();
            var cases = PhoneNumberBenchmarkData.Create(_phoneNumberUtil, PhoneNumberCount);

            // FindNumbers takes a single default region. Pick the most common one in the seed
            // set so a meaningful share of the numbers parse against region-local formats.
            _defaultRegion = cases[0].DefaultRegion;

            var sb = new StringBuilder(PhoneNumberCount * (Filler.Length + 16));
            for (var i = 0; i < cases.Length; i++)
            {
                sb.Append(Filler);
                sb.Append(cases[i].NumberToParse);
            }
            _text = sb.ToString();

            // Ordinary prose has lone digits in it ("3 apples"), each of which the matcher has to
            // consider and reject. The filler above has none, so that path went unmeasured.
            sb.Clear();
            for (var i = 0; i < cases.Length; i++)
            {
                sb.Append(" Lorem 3 ipsum dolor 7 sit amet, 2 consectetur 9 adipiscing elit. Call ");
                sb.Append(cases[i].NumberToParse);
            }
            _textWithStrayDigits = sb.ToString();
        }

        [Benchmark]
        public int FindNumbers_Valid()
        {
            var checksum = 0;
            foreach (var match in _phoneNumberUtil.FindNumbers(_text, _defaultRegion))
                checksum += match.RawString.Length;
            return checksum;
        }

        [Benchmark]
        public int FindNumbers_StrayDigits()
        {
            var checksum = 0;
            foreach (var match in _phoneNumberUtil.FindNumbers(_textWithStrayDigits, _defaultRegion))
                checksum += match.RawString.Length;
            return checksum;
        }

        // STRICT_GROUPING exercises AllNumberGroupsRemainGrouped, which the default VALID leniency
        // does not. Useful to measure the matcher's group-formatting validation path.
        [Benchmark]
        public int FindNumbers_StrictGrouping()
        {
            var checksum = 0;
            foreach (var match in _phoneNumberUtil.FindNumbers(_text, _defaultRegion,
                         PhoneNumberUtil.Leniency.STRICT_GROUPING, long.MaxValue))
                checksum += match.RawString.Length;
            return checksum;
        }
    }
}
