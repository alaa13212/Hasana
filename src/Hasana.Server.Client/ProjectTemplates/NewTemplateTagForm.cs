using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Server.Client.ProjectTemplates;

/// <summary>What adding a tag to a project template asks.</summary>
public sealed class NewTemplateTagForm
{
    [ValidDisplayName(Refusal.MissingTagName)]
    public string Name { get; set; } = string.Empty;
}
