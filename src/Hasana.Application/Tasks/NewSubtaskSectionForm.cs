using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What adding a section among a task's subtasks asks: the task and the section's name.</summary>
public sealed class NewSubtaskSectionForm
{
    public long TaskId { get; set; }

    [ValidDisplayName(Refusal.MissingSectionName)]
    public string Name { get; set; } = string.Empty;
}
