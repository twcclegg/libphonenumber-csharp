using System;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PhoneNumbers.Extensions
{
    public class PhoneNumberConverter : JsonConverter<PhoneNumbers.PhoneNumber>
    {
        private static readonly PhoneNumberUtil Util = PhoneNumberUtil.GetInstance();

        /// <summary>
        /// Reads a phone number from a JSON string in international format (leading <c>+</c>).
        /// </summary>
        /// <returns>The parsed number, or <see langword="null"/> for a JSON <c>null</c>.</returns>
        /// <exception cref="JsonException">The token is not a string, or the string is not a phone
        /// number; for the latter the <see cref="NumberParseException"/> is the inner exception.
        /// System.Text.Json adds the JSON path, and ASP.NET Core model binding reports it as a
        /// 400 validation error rather than a 500.</exception>
        public override PhoneNumbers.PhoneNumber Read(ref Utf8JsonReader reader, Type typeToConvert,
            JsonSerializerOptions options)
        {
            // The serializer already maps null to null for a reference type without calling the
            // converter; this covers callers that invoke the converter directly.
            if (reader.TokenType == JsonTokenType.Null)
                return null;

            if (reader.TokenType != JsonTokenType.String)
                throw new JsonException(
                    $"Expected a JSON string for a phone number but found {reader.TokenType}.");

            try
            {
                return Util.ParseAndKeepRawInput(reader.GetString(), null);
            }
            catch (NumberParseException e)
            {
                throw new JsonException($"The JSON string is not a valid phone number: {e.Message}", e);
            }
        }

        public override void Write(Utf8JsonWriter writer, PhoneNumbers.PhoneNumber value, JsonSerializerOptions options)
            => writer.WriteStringValue(Util.Format(value, PhoneNumberFormat.E164));
    }
}
