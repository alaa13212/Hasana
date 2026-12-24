using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hasana.RemoteService;

/// <summary>The JSON options both sides of every call use.</summary>
public static class RemoteJson
{
    public static readonly JsonSerializerOptions OPTIONS = CreateOptions();

    /// <summary>Serializes <paramref name="value" /> as its compile-time type, as the proxies send arguments.</summary>
    public static JsonElement ToElement<T>(T value) => JsonSerializer.SerializeToElement(value, OPTIONS);

    private static JsonSerializerOptions CreateOptions()
    {
        JsonSerializerOptions options = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
