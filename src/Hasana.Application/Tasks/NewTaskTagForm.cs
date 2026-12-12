using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What adding a new tag from a task asks: the task, the project it was opened from, if any, and the tag's name.</summary>
public sealed class NewTaskTagForm
{
    public long TaskId { get; set; }

    public long? OpenedFromProjectId { get; set; }

    [ValidDisplayName(Refusal.MissingTagName)]
    public string Name { get; set; } = string.Empty;
}
