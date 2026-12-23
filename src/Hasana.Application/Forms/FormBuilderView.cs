using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>
///     A Form as whoever may change it edits it: the Markdown above its questions, the plain text shown after sending, its questions and headings in order, and the words a question for the
///     Requested date starts with.
/// </summary>
public sealed record FormBuilderView(long Id, FormProject Project, string Name, string Introduction, string AfterSending, bool IsOpen, IReadOnlyList<FormQuestionView> Questions,
    string RequestedDateQuestion)
{
    /// <summary>The Form of <paramref name="readout" />, read with its project and team.</summary>
    public static FormBuilderView From(FormBuilderReadout readout)
    {
        Form form = readout.Form;
        return new FormBuilderView(form.Id, FormProject.From(form.Project), form.Name, readout.Introduction, form.AfterSending, form.IsOpen, FormQuestionView.ListOf(form), readout.RequestedDateQuestion);
    }
}
