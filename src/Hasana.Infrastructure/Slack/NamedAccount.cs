namespace Hasana.Infrastructure.Slack;

/// <summary>A Slack account with the name Hasana gives it and the person linked to it, null for one Hasana does not recognise.</summary>
internal sealed record NamedAccount(string Id, string Name, long? PersonId);
