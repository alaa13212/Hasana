using Hasana.Application.SignIn;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.SignIn;

/// <summary>A person's sessions, agent connections and Push devices, as a change to how they sign in ends them.</summary>
internal interface IPersonAccess
{
    /// <summary>The sign-in of the live session the person with <paramref name="personId" /> has in this browser; null when they have none.</summary>
    Task<SessionSignIn?> FindHereAsync(long personId, CancellationToken cancellationToken);

    /// <summary>
    ///     Raises the <see cref="Person.SessionVersion" /> of the person with <paramref name="personId" />, and ends their agent connections, their codes
    ///     no agent has used and Push in every other browser, all in the open transaction, which holds the person from then on. Answers what
    ///     <see cref="FindHereAsync" /> found before, at the new version, for <see cref="ICurrentSession.ContinueAsync" /> once the transaction is committed.
    /// </summary>
    Task<SessionSignIn?> EndElsewhereAsync(long personId, CancellationToken cancellationToken);
}
