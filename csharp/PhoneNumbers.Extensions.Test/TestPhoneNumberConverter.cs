using System.Text;
using System.Text.Json;
using Xunit;

namespace PhoneNumbers.Extensions.Test
{
    /// <summary>
    /// Bad input must surface as <see cref="JsonException"/>: that is what System.Text.Json adds a
    /// path to and what ASP.NET Core model binding turns into a 400. Anything else escapes as a 500.
    /// </summary>
    public class TestPhoneNumberConverter
    {
        private sealed class Dto
        {
            public PhoneNumbers.PhoneNumber? Phone { get; set; }
        }

        private static readonly JsonSerializerOptions Options = PhoneNumberJsonOptions.Create(
            new JsonSerializerOptions { TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver() });

        [Theory]
        [InlineData("\"not a number\"")]
        [InlineData("\"6502530000\"")]   // no + and no default region
        [InlineData("\"\"")]
        [InlineData("\"+1\"")]
        public void Read_UnparseableString_ThrowsJsonExceptionWrappingNumberParseException(string json)
        {
            var ex = Assert.Throws<JsonException>(
                () => JsonSerializer.Deserialize<PhoneNumbers.PhoneNumber>(json, PhoneNumberJsonOptions.Default));
            Assert.IsType<NumberParseException>(ex.InnerException);
        }

        [Theory]
        [InlineData("16502530000")]
        [InlineData("true")]
        [InlineData("{}")]
        [InlineData("[]")]
        public void Read_NonStringToken_ThrowsJsonException(string json)
        {
            Assert.Throws<JsonException>(
                () => JsonSerializer.Deserialize<PhoneNumbers.PhoneNumber>(json, PhoneNumberJsonOptions.Default));
        }

        [Fact]
        public void Read_InvalidPropertyValue_ThrowsJsonExceptionWithPath()
        {
            var ex = Assert.Throws<JsonException>(
                () => JsonSerializer.Deserialize<Dto>("{\"Phone\":\"not a number\"}", Options));
            Assert.Equal("$.Phone", ex.Path);
            Assert.IsType<NumberParseException>(ex.InnerException);
        }

        [Fact]
        public void Read_Null_ReturnsNull()
        {
            Assert.Null(JsonSerializer.Deserialize<PhoneNumbers.PhoneNumber>("null", PhoneNumberJsonOptions.Default));
            Assert.Null(JsonSerializer.Deserialize<Dto>("{\"Phone\":null}", Options)!.Phone);

            // Called directly, too, as a custom serializer setup might.
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes("null"));
            reader.Read();
            Assert.Null(new PhoneNumberConverter().Read(ref reader, typeof(PhoneNumbers.PhoneNumber),
                PhoneNumberJsonOptions.Default));
        }

        [Fact]
        public void Read_ValidString_StillParses()
        {
            var number = JsonSerializer.Deserialize<Dto>("{\"Phone\":\"+1 650-253-0000\"}", Options)!.Phone;
            Assert.NotNull(number);
            Assert.Equal(1, number!.CountryCode);
            Assert.Equal(6502530000UL, number.NationalNumber);
        }
    }
}
