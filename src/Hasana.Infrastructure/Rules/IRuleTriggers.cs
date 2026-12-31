using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.MyWork;

namespace Hasana.Infrastructure.Rules;

/// <summary>Notes what a save does to tasks and queues the Rules it starts.</summary>
internal interface IRuleTriggers
{
    /// <summary>Notes what the save that is about to run does to tasks, as <see cref="TaskHappening" /> tells it, and names the open change in each change it adds that can be undone.</summary>
    void Note();

    /// <summary>Notes that a save asked <paramref name="asked" /> for answers, to be queued for with the next save.</summary>
    void NoteAsked(IReadOnlyCollection<NewlyAsked> asked);

    /// <summary>Notes that nothing expected of the task with <paramref name="taskId" /> is missing any more, to be queued for with the next save.</summary>
    void NoteDelivered(long taskId);

    /// <summary>Queues a <see cref="RunRules" /> for each noted task whose projects, whose Intake while it waits there, or whose people on their My Tasks have Rules it starts, once the save ran; for a change a Rule made, only Rules that others may set off, and none that led to it.</summary>
    Task QueueAsync(CancellationToken cancellationToken);

    /// <summary>Forgets what was noted, for a save that failed.</summary>
    void Forget();

    /// <summary>Starts no Rule for anything saved from now on.</summary>
    void StartNone();
}
