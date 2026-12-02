using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OrderManagement.Api.Serialization;

/// <summary>
/// Writes timestamps in UTC with a <c>Z</c> suffix, as in the contract example (<c>2026-11-27T14:00:00Z</c>),
/// instead of the default <c>+00:00</c> offset. Fractional seconds appear only when present.
/// </summary>
public sealed class UtcDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
{
    private const string Format = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'";

    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetDateTimeOffset();

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.UtcDateTime.ToString(Format, CultureInfo.InvariantCulture));
    }
}
