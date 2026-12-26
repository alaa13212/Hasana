using System.Text.Json;

namespace Hasana.Server.Client.Reading;

/// <summary>A read of <paramref name="Route" /> with <paramref name="Arguments" />, as the proxies send it.</summary>
public readonly record struct EarlyRead(string Route, params JsonElement[] Arguments)
{
    /// <summary>What tells this read from others.</summary>
    internal string Key => $"{Route}?{JsonSerializer.Serialize(Arguments)}";
}
