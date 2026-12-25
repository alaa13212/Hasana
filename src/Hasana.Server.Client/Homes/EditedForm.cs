using Hasana.Application.Changes;
using Hasana.Application.Forms;
using Hasana.Application.ProjectTemplates;

namespace Hasana.Server.Client.Homes;

/// <summary>A Form as it was read to be changed: what it belongs to and may name, and what saving it replaces.</summary>
/// <param name="Version">Which save of it this is.</param>
/// <param name="LastSave">Who saved it last.</param>
public sealed record EditedForm(FormBuilderView View, FormContentForm Content, int Version, LastSave? LastSave)
{
    /// <summary>The Form of a project.</summary>
    public static EditedForm From(FormBuilderView form) => new(form, FormContentForm.From(form), form.Saves, form.LastSave);

    /// <summary>The Form of a project template.</summary>
    public static EditedForm From(TemplateFormDetail form) => new(form.Form, form.Content, form.Version, form.LastSave);
}
