namespace Hasana.Application.DailyChecks;

/// <summary>A channel Slack shows the app, by Slack's id.</summary>
/// <param name="HasApp">Whether the app was invited to it.</param>
public sealed record SlackChannel(string ChannelId, string Name, bool HasApp);
