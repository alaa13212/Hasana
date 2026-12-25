using Hasana.Application.Forms;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Rules;

namespace Hasana.Server.Client.Homes;

/// <summary>A Form as it was read to be changed: what it belongs to and may name, and what saving it replaces.</summary>
/// <param name="Version">Which save of it this is; 0 where the last save counts.</param>
/// <param name="LastSave">Who saved it last; null where nobody is told.</param>
public sealed record EditedForm(FormBuilderView View, FormContentForm Content, int Version = 0, RuleSave? LastSave = null)
{
    /// <summary>The Form of a project.</summary>
    public static EditedForm From(FormBuilderView form) => new(form, FormContentForm.From(form));

    /// <summary>The Form of a project template.</summary>
    public static EditedForm From(TemplateFormDetail form) => new(form.Form, form.Content, form.Version, form.LastSave);
}
