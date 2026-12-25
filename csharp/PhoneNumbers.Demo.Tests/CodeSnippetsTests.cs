using PhoneNumbers.Demo;
using Xunit;

namespace PhoneNumbers.Demo.Tests;

public class CodeSnippetsTests
{
    [Theory]
    [InlineData("", "\"\"")]
    [InlineData("+1 650 253 0000", "\"+1 650 253 0000\"")]
    [InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
    [InlineData("a\\b", "\"a\\\\b\"")]
    [InlineData("one\r\ntwo\tthree", "\"one\\r\\ntwo\\tthree\"")]
    [InlineData("a\u2028b\0", "\"a\\u2028b\\u0000\"")]
    [InlineData("\u202A+1\u202C", "\"\\u202A+1\\u202C\"")] // the invisible marks a pasted contact number carries
    [InlineData("東京 {0} 📞", "\"東京 {0} 📞\"")]
    public void literal_quotes_and_escapes_text(string value, string expected)
    {
        Assert.Equal(expected, CodeSnippets.Literal(value));
    }

    [Fact]
    public void literal_escapes_half_a_surrogate_pair()
    {
        Assert.Equal("\"\\uD83D\"", CodeSnippets.Literal("\uD83D"));
    }

    [Fact]
    public void input_cannot_break_out_of_its_string()
    {
        var snippet = CodeSnippets.Parse("1\"); Evil(\"\n", "US");

        Assert.Contains("util.Parse(\"1\\\"); Evil(\\\"\\n\", \"US\");", snippet);
    }
}
