using System.Text.Json;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Tests;

/// <summary>One call recorded by <see cref="FakeRemoteServer" />, with its route and serialized JSON arguments.</summary>
public sealed record RecordedCall(string Route, JsonElement[] Arguments)
{
    /// <summary>Deserializes the argument at <paramref name="index" /> as <typeparamref name="T" />.</summary>
    public static T Argument<T>(JsonElement[] arguments, int index = 0) =>
        arguments[index].Deserialize<T>(RemoteJson.OPTIONS)!;

    /// <summary>Deserializes the argument at <paramref name="index" /> as <typeparamref name="T" />.</summary>
    public T Argument<T>(int index = 0) =>
        Argument<T>(Arguments, index);
}
