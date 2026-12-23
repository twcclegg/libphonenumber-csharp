using PhoneNumbers.Test;
using Xunit;

namespace PhoneNumbers.Extensions.Test
{
    /// <summary>
    /// The public surface of libphonenumber-csharp.extensions, as approved in
    /// PublicApi/PhoneNumbers.Extensions.approved.txt. This package exists to grow, so a failure here
    /// is usually just the approved file to update - see <see cref="PublicApiSnapshot"/>.
    /// </summary>
    public class TestPublicApiSnapshot
    {
        [Fact]
        public void PublicApiMatchesApprovedSnapshot() =>
            PublicApiSnapshot.AssertMatchesApproved(typeof(PhoneNumberExtensions).Assembly);
    }
}
