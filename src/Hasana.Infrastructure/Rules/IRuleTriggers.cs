using Hasana.Application.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Notes what a save does to tasks and queues the Rules it starts.</summary>
internal interface IRuleTriggers
{
    /// <summary>Notes the tasks the save that is about to run adds to a project, moves to a section or gives a status.</summary>
    void Note();

    /// <summary>Queues a <see cref="RunRules" /> for each noted task whose projects have Rules it starts, once the save ran.</summary>
    Task QueueAsync(CancellationToken cancellationToken);

    /// <summary>Forgets what was noted, for a save that failed.</summary>
    void Forget();

    /// <summary>Starts no Rule for anything saved from now on.</summary>
    void StartNone();
}
