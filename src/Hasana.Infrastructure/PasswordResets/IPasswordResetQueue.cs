namespace Hasana.Infrastructure.PasswordResets;

/// <summary>The requests for a password reset link, of which at most one waits for each email.</summary>
internal interface IPasswordResetQueue
{
    /// <summary>
    ///     Queues <paramref name="request" /> to run from <paramref name="runAt" />, or from the earlier time of the one that waits for the same email, which it replaces;
    ///     does the same work whether or not one waits.
    /// </summary>
    Task EnqueueAsync(SendPasswordReset request, DateTimeOffset runAt, CancellationToken cancellationToken);

    /// <summary>Lets the request that waits for the normalised <paramref name="email" /> run now; does nothing when none waits.</summary>
    Task HastenAsync(string email, CancellationToken cancellationToken);

    /// <summary>Removes the requests for the normalised <paramref name="email" /> made until <paramref name="askedUntil" />, those a worker has claimed too, except those that ran out of attempts.</summary>
    Task RemoveAsync(string email, DateTimeOffset askedUntil, CancellationToken cancellationToken);
}
