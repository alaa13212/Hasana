using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What relating two tasks, or taking the relation away, asks: the task whose pane is open and the one to relate to it.</summary>
public sealed class RelateTaskForm
{
    public long TaskId { get; set; }

    /// <summary>The id of the task to relate; null until one is picked.</summary>
    [Chosen(Refusal.MissingTask, Refusal.UnknownTask)]
    public long? RelatedId { get; set; }
}
