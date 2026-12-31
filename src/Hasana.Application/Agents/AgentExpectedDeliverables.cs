using Hasana.Application.Extensions;
using Hasana.Application.Tasks;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>The Expected deliverables of a task as an agent reads them.</summary>
/// <param name="Needed">How many are needed, those delivered among them.</param>
/// <param name="Missing">What those that are needed and not delivered go by.</param>
public sealed record AgentExpectedDeliverables(int Delivered, int Needed, IReadOnlyList<string> Missing, bool CanAdd, IReadOnlyList<AgentExpectedDeliverable> Items)
{
    /// <summary>The Expected deliverables of <paramref name="task" />.</summary>
    public static AgentExpectedDeliverables Of(TaskDetail task) => new(
        task.Expected.Progress.Delivered,
        task.Expected.Progress.Needed,
        task.Expected.MissingNames.Select(name => name.ForAgent()).ToList(),
        task.Expected.CanAdd,
        task.Expected.Items.Select(item => AgentExpectedDeliverable.From(item, task.Review)).ToList());
}
