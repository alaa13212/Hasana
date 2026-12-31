namespace Hasana.Server.Apis.Tests;

/// <summary>A channel of <see cref="FakeSlack" /> and the ids of its members.</summary>
internal sealed record FakeSlackChannel(string Name, IReadOnlyList<string> Members)
{
    public bool IsPrivate { get; init; }

    public bool IsArchived { get; init; }

    /// <summary>Whether the app was invited to it.</summary>
    public bool HasApp { get; init; } = true;

    /// <summary>Whether the app may not post in it; null when Slack does not say.</summary>
    public bool? IsReadOnly { get; init; } = false;
}
