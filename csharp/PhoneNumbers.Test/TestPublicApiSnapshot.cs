using Xunit;

namespace PhoneNumbers.Test
{
    /// <summary>
    /// The public surface of libphonenumber-csharp, as approved in PublicApi/PhoneNumbers.approved.txt.
    /// A failure here means a public member was added, changed or removed: see
    /// <see cref="PublicApiSnapshot"/> for how to accept it, and AGENTS.md for why an addition to this
    /// package needs sign-off before it is accepted.
    /// </summary>
    public class TestPublicApiSnapshot
    {
        [Fact]
        public void PublicApiMatchesApprovedSnapshot() =>
            PublicApiSnapshot.AssertMatchesApproved(typeof(PhoneNumberUtil).Assembly);
    }
}
