using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>A Form as whoever may change it edits it: the Markdown above its questions, the plain text shown after sending, and its questions and headings in order.</summary>
public sealed record FormBuilderView(long Id, FormProject Project, string Name, string Introduction, string AfterSending, bool IsOpen, IReadOnlyList<FormQuestionView> Questions)
{
    /// <summary>The Form <paramref name="form" />, read with its project and team, its introduction holding the names <paramref name="introduction" /> does.</summary>
    public static FormBuilderView From(Form form, string introduction) =>
        new(form.Id, FormProject.From(form.Project), form.Name, introduction, form.AfterSending, form.IsOpen, FormQuestionView.ListOf(form));
}
