using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Notes what a save does to tasks and queues the Rules it starts.</summary>
internal interface IRuleTriggers
{
    /// <summary>Notes what the save that is about to run does to tasks, as <see cref="TaskHappening" /> tells it, unless a Rule makes it.</summary>
    void Note();

    /// <summary>Queues a <see cref="RunRules" /> for each noted task whose projects have Rules it starts, once the save ran.</summary>
    Task QueueAsync(CancellationToken cancellationToken);

    /// <summary>Forgets what was noted, for a save that failed.</summary>
    void Forget();

    /// <summary>Starts no Rule for anything saved from now on.</summary>
    void StartNone();
}
