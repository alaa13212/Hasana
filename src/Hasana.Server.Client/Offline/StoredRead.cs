using System.Text.Json;
using Hasana.Application.LiveUpdates;

namespace Hasana.Server.Client.Offline;

/// <summary>A read whose answer is stored on this device.</summary>
/// <param name="Arguments">What was asked, as JSON.</param>
/// <param name="About">The project or task it is about; null for one about neither.</param>
public sealed record StoredRead(string Route, string Arguments, LiveItem? About)
{
    private const char SEPARATOR = '?';

    /// <summary>What the answer is stored under.</summary>
    public string Key => $"{Route}{SEPARATOR}{Arguments}";

    /// <summary>Whether everybody gets the same answer, signed in or not.</summary>
    public bool IsPublic => Route == StoredReads.BRANDING;

    /// <summary>The read of <paramref name="route" /> with <paramref name="arguments" />; null when its answers are not stored.</summary>
    public static StoredRead? Find(string route, JsonElement[] arguments) =>
        StoredReads.ABOUT.TryGetValue(route, out Func<JsonElement[], LiveItem?>? about) ? new StoredRead(route, JsonSerializer.Serialize(arguments), about(arguments)) : null;

    /// <summary>What was asked, as <see cref="Find" /> takes it.</summary>
    public JsonElement[] ReadArguments() => JsonSerializer.Deserialize<JsonElement[]>(Arguments) ?? [];

    /// <summary>The read whose answer is stored under <paramref name="key" />; null when it is none.</summary>
    public static StoredRead? Parse(string key) =>
        key.Split(SEPARATOR, 2) is [{ } route, { } arguments] ? Find(route, JsonSerializer.Deserialize<JsonElement[]>(arguments) ?? []) : null;
}
