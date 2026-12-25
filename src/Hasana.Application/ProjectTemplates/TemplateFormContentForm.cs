using Hasana.Application.Forms;
using Hasana.Application.Validation;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What saving a Form of a project template asks: its content, whose <see cref="FormContentForm.FormId" /> names it, and the version the answers change.</summary>
public sealed class TemplateFormContentForm : ICompositeForm
{
    public FormContentForm Content { get; set; } = new();

    /// <summary>The <see cref="TemplateFormDetail.Version" /> the answers change.</summary>
    public int Version { get; set; }

    IEnumerable<object> ICompositeForm.Parts => RefusalRules.FormsOf(Content);
}
