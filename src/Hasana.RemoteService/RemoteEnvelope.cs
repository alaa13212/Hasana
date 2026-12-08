using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hasana.RemoteService;

/// <summary>Wraps every response, so a result, a domain error and a fault are never confused.</summary>
public sealed class RemoteEnvelope
{
    public RemoteStatus Status { get; init; }

    /// <summary>The return value when <see cref="Status" /> is <see cref="RemoteStatus.Ok" /> and the method returns one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Result { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RemoteError? Error { get; init; }

    /// <summary>Finds a fault in the server log.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CorrelationId { get; init; }

    /// <summary>A message safe to show anyone.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Message { get; init; }

    /// <summary>The full exception, sent in Development only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Detail { get; init; }
}
