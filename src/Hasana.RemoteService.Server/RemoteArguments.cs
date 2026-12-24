using System.Text.Json;

namespace Hasana.RemoteService.Server;

/// <summary>The positional arguments of one call, read as each parameter's type.</summary>
public sealed class RemoteArguments
{
    private const int CHUNK_BYTES = 16 * 1024;

    private readonly IReadOnlyList<JsonElement> _arguments;

    private RemoteArguments(IReadOnlyList<JsonElement> arguments) => _arguments = arguments;

    public T Get<T>(int index)
    {
        if (index >= _arguments.Count)
            throw new RemoteArgumentException(new IndexOutOfRangeException($"Argument {index} is missing."));

        try
        {
            return _arguments[index].Deserialize<T>(RemoteJson.OPTIONS)!;
        }
        catch (JsonException ex)
        {
            throw new RemoteArgumentException(ex);
        }
    }

    /// <summary>
    ///     Reads the JSON array <paramref name="call" /> holds; throws <see cref="RemoteCallTooLargeException" /> once its body is over its limit and
    ///     <see cref="RemoteArgumentException" /> at the first argument over its count.
    /// </summary>
    internal static async Task<RemoteArguments> ReadAsync(RemoteCall call)
    {
        using MemoryStream json = new();
        byte[] chunk = new byte[CHUNK_BYTES];
        int read;
        while ((read = await call.Http.Request.Body.ReadAsync(chunk, call.Http.RequestAborted)) > 0)
        {
            if (json.Length + read > call.BodyLimit)
                throw new RemoteCallTooLargeException();

            json.Write(chunk, 0, read);
        }

        return Parse(json.GetBuffer().AsSpan(0, (int)json.Length), call.ArgumentCount);
    }

    private static RemoteArguments Parse(ReadOnlySpan<byte> json, int count)
    {
        Utf8JsonReader reader = new(json);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray)
            throw new RemoteArgumentException(new JsonException("The arguments are not an array."));

        List<JsonElement> arguments = new(count);
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (arguments.Count == count)
                throw new RemoteArgumentException(new JsonException($"More than {count} arguments are sent."));

            arguments.Add(JsonElement.ParseValue(ref reader));
        }

        RefuseTrailingContent(ref reader);
        return new RemoteArguments(arguments);
    }

    /// <summary>Throws a <see cref="JsonException" /> when anything but white space follows the array <paramref name="reader" /> has read.</summary>
    private static void RefuseTrailingContent(ref Utf8JsonReader reader) => reader.Read();
}
