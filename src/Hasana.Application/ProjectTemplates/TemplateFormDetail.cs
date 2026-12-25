using Hasana.Application.Changes;
using Hasana.Application.Forms;

namespace Hasana.Application.ProjectTemplates;

/// <summary>A Form of a project template as whoever may change it edits it.</summary>
/// <param name="Form">What the Form belongs to and may name, its questions left to <paramref name="Content" />.</param>
/// <param name="Version">Which save of the Form this is.</param>
public sealed record TemplateFormDetail(long TemplateId, FormBuilderView Form, FormContentForm Content, int Version, LastSave LastSave)
{
    /// <summary>The Form <paramref name="readout" /> holds, read with who saved it last, with its <paramref name="content" /> as it is edited.</summary>
    public static TemplateFormDetail From(TemplateFormReadout readout, FormContentForm content) =>
        new(readout.Template.Id, FormBuilderView.From(readout), content, readout.Part.Version, new LastSave(readout.Part.SavedBy.Name, readout.Part.SavedAt));
}
