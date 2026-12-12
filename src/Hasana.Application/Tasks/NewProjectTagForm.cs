using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What adding a tag to a project's list asks: the project and the tag's name.</summary>
public sealed class NewProjectTagForm
{
    public long ProjectId { get; set; }

    [ValidDisplayName(Refusal.MissingTagName)]
    public string Name { get; set; } = string.Empty;
}
