using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What tagging a task asks: the task and the tag's name, which makes the tag when the workspace has none by it.</summary>
public sealed class AddTagForm
{
    public long TaskId { get; set; }

    [ValidDisplayName(Refusal.MissingTagName)]
    public string Name { get; set; } = string.Empty;
}
