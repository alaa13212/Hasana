namespace Hasana.Application.PasswordResets;

/// <param name="Token">The secret in the link a workspace admin passes on; the link is <see cref="PasswordResetLink.PathOf" /> this token.</param>
public sealed record CopiedPasswordResetLink(string Token);
