namespace Hasana.Infrastructure.PasswordResets;

/// <summary>The waiting requests for a password reset link, at most one for each email.</summary>
internal interface IPasswordResetQueue
{
    /// <summary>
    ///     Queues <paramref name="request" /> to run from <paramref name="runAt" />, or from the earlier time of the one that waits for the same email, which it replaces;
    ///     does the same work whether or not one waits.
    /// </summary>
    Task EnqueueAsync(SendPasswordReset request, DateTimeOffset runAt, CancellationToken cancellationToken);

    /// <summary>Removes every request for the normalised <paramref name="email" />, those a worker has claimed too, except those that ran out of attempts.</summary>
    Task RemoveAllAsync(string email, CancellationToken cancellationToken);
}
