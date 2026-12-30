using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hasana.RemoteService;

/// <summary>Reads the result out of a successful envelope in one pass.</summary>
public static class RemoteAnswerReader
{
    private static readonly string STATUS = JsonNamingPolicy.CamelCase.ConvertName(nameof(RemoteEnvelope.Status));
    private static readonly string RESULT = JsonNamingPolicy.CamelCase.ConvertName(nameof(RemoteEnvelope.Result));

    /// <summary>The result in <paramref name="envelope" />; null for one that holds anything but a success and its result, as <c>RemoteDispatcher</c> writes them, or that cannot be read.</summary>
    public static RemoteAnswer<TResult>? Read<TResult>(byte[] envelope)
    {
        try
        {
            Utf8JsonReader reader = new(envelope);
            if (!TryMoveToResult(ref reader))
                return null;

            int start = (int)reader.TokenStartIndex;
            JsonConverter<TResult> converter = (JsonConverter<TResult>)RemoteJson.OPTIONS.GetConverter(typeof(TResult));
            TResult result = converter.Read(ref reader, typeof(TResult), RemoteJson.OPTIONS)!;
            int end = (int)reader.BytesConsumed;
            return reader.Read() && reader.TokenType == JsonTokenType.EndObject && !reader.Read() ? new RemoteAnswer<TResult>(result, envelope.AsMemory(start..end)) : null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>What <see cref="Read" /> answers, reading a large <paramref name="envelope" /> in pieces with a pause between them.</summary>
    public static async Task<RemoteAnswer<TResult>?> ReadAsync<TResult>(byte[] envelope, CancellationToken cancellationToken)
    {
        if (envelope.Length <= PausingStream.PIECE_BYTES)
            return Read<TResult>(envelope);

        if (FindResult(envelope) is not { } json)
            return null;

        try
        {
            await using PausingStream pieces = new(json);
            TResult result = (await JsonSerializer.DeserializeAsync<TResult>(pieces, RemoteJson.OPTIONS, cancellationToken))!;
            return new RemoteAnswer<TResult>(result, json);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The text of the result in a successful <paramref name="envelope" />, taken to end with it; null for any other envelope.</summary>
    private static ArraySegment<byte>? FindResult(byte[] envelope)
    {
        try
        {
            Utf8JsonReader reader = new(envelope);
            if (!TryMoveToResult(ref reader) || envelope[^1] != '}')
                return null;

            int start = (int)reader.TokenStartIndex;
            return new ArraySegment<byte>(envelope, start, envelope.Length - 1 - start);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Moves <paramref name="reader" /> to the first token of the result; whether a successful envelope has one there that is not null.</summary>
    private static bool TryMoveToResult(ref Utf8JsonReader reader) =>
        reader.Read() && reader.TokenType == JsonTokenType.StartObject
                      && IsNext(ref reader, STATUS)
                      && IsNext(ref reader, nameof(RemoteStatus.Ok))
                      && IsNext(ref reader, RESULT)
                      && reader.Read() && reader.TokenType != JsonTokenType.Null;

    private static bool IsNext(ref Utf8JsonReader reader, string text) => reader.Read() && reader.TokenType is JsonTokenType.PropertyName or JsonTokenType.String && reader.ValueTextEquals(text);
}
