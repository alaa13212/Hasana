namespace Hasana.Server.Apis.Tests;

/// <summary>An account of <see cref="FakeSlack" />, with an empty display name unless it set one.</summary>
internal sealed record FakeSlackAccount(string RealName, string DisplayName = "")
{
    public bool IsBot { get; init; }

    public bool IsClosed { get; init; }

    /// <summary>The email Slack tells an app that may read it; null for none.</summary>
    public string? Email { get; init; }

    /// <summary>The emoji of its status, such as ":palm_tree:"; empty without one.</summary>
    public string StatusEmoji { get; init; } = string.Empty;

    /// <summary>The words of its status.</summary>
    public string StatusText { get; init; } = string.Empty;

    /// <summary>When its status ends; null for never.</summary>
    public DateTimeOffset? StatusEndsAt { get; init; }

    /// <summary>Whether it is of a Slack workspace that shares a channel with this one.</summary>
    public bool IsOfOtherWorkspace { get; init; }
}
