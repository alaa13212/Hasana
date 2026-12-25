using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What making a Form in a project template asks: the template and the Form's name.</summary>
public sealed class NewTemplateFormForm
{
    public long TemplateId { get; set; }

    [ValidDisplayName(Refusal.MissingFormName)]
    public string Name { get; set; } = string.Empty;
}
