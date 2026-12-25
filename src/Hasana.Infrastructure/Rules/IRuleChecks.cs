namespace Hasana.Infrastructure.Rules;

/// <summary>Has the Rules looked over that name something which goes or comes back.</summary>
internal interface IRuleChecks
{
    /// <summary>Notes what the save about to be made takes away or brings back, and keeps the names of the sections it removes that Rules name.</summary>
    Task NoteAsync(CancellationToken cancellationToken);

    /// <summary>Queues the check of the Rules that what was noted concerns.</summary>
    Task QueueNotedAsync(CancellationToken cancellationToken);

    /// <summary>Drops what was noted for a save that failed.</summary>
    void Forget();

    /// <summary>Queues the check of the Rules that name any of <paramref name="things" />.</summary>
    Task QueueUsersAsync(NamedThings things, CancellationToken cancellationToken);

    /// <summary>Queues the check of the Rules that name a Form of the project with <paramref name="projectId" />, which may be deleted.</summary>
    Task QueueFormUsersAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>Queues the check of the Rules with <paramref name="ruleIds" />.</summary>
    Task QueueAsync(IEnumerable<long> ruleIds, CancellationToken cancellationToken);

    /// <summary>Queues the check of the Rules of the project with <paramref name="projectId" />.</summary>
    Task QueueOfProjectAsync(long projectId, CancellationToken cancellationToken);
}
