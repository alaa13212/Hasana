namespace Hasana.Infrastructure.PasswordResets;

/// <summary>The waiting requests for a password reset link, at most one for each email.</summary>
internal interface IPasswordResetQueue
{
    /// <summary>
    ///     Queues <paramref name="request" />, which no worker runs before <paramref name="runAt" />, in the place of the one that waits for the same email, if any;
    ///     does the same work whether or not one waits.
    /// </summary>
    Task EnqueueAsync(SendPasswordReset request, DateTimeOffset runAt, CancellationToken cancellationToken);
}
