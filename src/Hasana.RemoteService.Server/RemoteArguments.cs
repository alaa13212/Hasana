using System.Text.Json;

namespace Hasana.RemoteService.Server;

/// <summary>The positional arguments of one call, read as each parameter's type.</summary>
public sealed class RemoteArguments
{
    private readonly JsonElement[] _arguments;

    private RemoteArguments(JsonElement[] arguments) => _arguments = arguments;

    public T Get<T>(int index)
    {
        if (index >= _arguments.Length)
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

    internal static async Task<RemoteArguments> ReadAsync(Stream body, CancellationToken cancellationToken)
    {
        JsonElement[] arguments = await JsonSerializer.DeserializeAsync<JsonElement[]>(body, RemoteJson.OPTIONS, cancellationToken)
                                  ?? [];
        return new RemoteArguments(arguments);
    }
}
