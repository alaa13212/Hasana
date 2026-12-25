namespace Hasana.Infrastructure.Rules;

/// <summary>Has the Rules looked over that name something which goes or comes back.</summary>
internal interface IRuleChecks
{
    /// <summary>Notes what the save about to be made takes away or brings back, and keeps the names of the sections it removes and of the Custom fields it renames that Rules name.</summary>
    Task NoteAsync(CancellationToken cancellationToken);

    /// <summary>Queues the check of the Rules that what was noted concerns.</summary>
    Task QueueNotedAsync(CancellationToken cancellationToken);

    /// <summary>Drops what was noted for a save that failed.</summary>
    void Forget();

    /// <summary>Queues the check of the Rules that name any of <paramref name="things" />.</summary>
    Task QueueUsersAsync(NamedThings things, CancellationToken cancellationToken);

    /// <summary>Queues the check of the Rules that name the project with <paramref name="projectId" />, which was deleted or is back, or a Form of it, and of those of Intakes that use its Custom fields or Tags.</summary>
    Task QueueUsersOfProjectAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>Queues the check of the Rules with <paramref name="ruleIds" />.</summary>
    Task QueueAsync(IEnumerable<long> ruleIds, CancellationToken cancellationToken);

    /// <summary>Queues the check of the Rules of the project with <paramref name="projectId" />.</summary>
    Task QueueOfProjectAsync(long projectId, CancellationToken cancellationToken);
}
