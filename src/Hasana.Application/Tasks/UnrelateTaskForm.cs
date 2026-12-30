using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What taking the relation of two tasks away asks: the task whose pane is open and the link to take off it.</summary>
public sealed class UnrelateTaskForm
{
    public long TaskId { get; set; }

    /// <summary>The <c>LinkId</c> of the related task; null until one is chosen.</summary>
    [Chosen(Refusal.MissingTask, Refusal.UnknownTask)]
    public long? LinkId { get; set; }
}
