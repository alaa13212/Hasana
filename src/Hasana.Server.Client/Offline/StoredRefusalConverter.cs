using System.Text.Json;
using System.Text.Json.Serialization;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Offline;

/// <summary>Stores a <see cref="Refusal" /> by its name; one that this version does not know is read as none.</summary>
internal sealed class StoredRefusalConverter : JsonConverter<Refusal?>
{
    public override Refusal? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Enum.TryParse(reader.GetString(), out Refusal refusal) && Enum.IsDefined(refusal) ? refusal : null;

    public override void Write(Utf8JsonWriter writer, Refusal? value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}
