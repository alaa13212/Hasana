namespace Hasana.Infrastructure.GitHub;

/// <summary>A newly created app with its keys.</summary>
internal sealed record GitHubAppKeys(long AppId, string Slug, string PrivateKey, string WebhookSecret);
