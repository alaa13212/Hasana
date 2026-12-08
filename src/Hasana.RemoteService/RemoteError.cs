using System.Text.Json;

namespace Hasana.RemoteService;

/// <summary>A domain exception on the wire: a stable type key and its data.</summary>
public sealed record RemoteError(string Type, JsonElement Data);
