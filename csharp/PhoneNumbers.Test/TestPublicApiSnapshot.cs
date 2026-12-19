using System;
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
        private const string ApprovedPath = "PublicApi/Sample.approved.txt";
        private const string ReceivedPath = "PublicApi/Sample.net10.0.received.txt";

        [Fact]
        public void PublicApiMatchesApprovedSnapshot() =>
            PublicApiSnapshot.AssertMatchesApproved(typeof(PhoneNumberUtil).Assembly);

        // The comparison counts leading whitespace, so the failure message has to show it. Trimming
        // it from the listed lines once made an indentation-only change fail with nothing listed.
        [Fact]
        public void MismatchListsAnIndentationOnlyChange()
        {
            const string approved = "namespace Sample\n{\n    public class Widget { }\n}\n";
            const string received = "namespace Sample\n{\n        public class Widget { }\n}\n";

            var message = PublicApiSnapshot.DescribeMismatch("Sample", ApprovedPath, ReceivedPath, approved, received);

            Assert.Contains("-     public class Widget { }", message, StringComparison.Ordinal);
            Assert.Contains("+         public class Widget { }", message, StringComparison.Ordinal);
        }

        // A line that only moved is on both sides, so there is nothing to list. The message has to
        // say so and how to see the difference, rather than fail with an empty list.
        [Fact]
        public void MismatchExplainsAChangeThatAddsOrRemovesNoLine()
        {
            const string approved = "namespace Sample\n{\n    public class A { }\n    public class B { }\n}\n";
            const string received = "namespace Sample\n{\n    public class B { }\n    public class A { }\n}\n";

            var message = PublicApiSnapshot.DescribeMismatch("Sample", ApprovedPath, ReceivedPath, approved, received);

            Assert.Contains("No line was added or removed", message, StringComparison.Ordinal);
            Assert.Contains($"git diff --no-index \"{ApprovedPath}\" \"{ReceivedPath}\"", message, StringComparison.Ordinal);
            Assert.DoesNotContain(message.Split('\n'),
                line => line.StartsWith("+ ", StringComparison.Ordinal) || line.StartsWith("- ", StringComparison.Ordinal));
        }
    }
}
