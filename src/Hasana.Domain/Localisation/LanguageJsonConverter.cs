using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hasana.Domain.Localisation;

/// <summary>Writes a <see cref="Language" /> as its code and reads a code back, as null when no listed language has it.</summary>
internal sealed class LanguageJsonConverter : JsonConverter<Language>
{
    public override Language? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Language.Find(reader.GetString());

    public override void Write(Utf8JsonWriter writer, Language value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Code);
}
