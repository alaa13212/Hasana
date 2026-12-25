namespace Hasana.Infrastructure.Slack;

/// <summary>A link in a message and the words it shows as.</summary>
internal readonly record struct SlackTextLink(string Address, string Label);
