namespace Hasana.Infrastructure.PasswordResets;

/// <summary>The job that emails a password reset link to the password account with <paramref name="Email" />, normalised, if there is one; somebody asked for it at <paramref name="AskedAt" />.</summary>
internal sealed record SendPasswordReset(string Email, DateTimeOffset AskedAt);
