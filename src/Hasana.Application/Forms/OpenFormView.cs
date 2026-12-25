using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>An open Form as whoever fills it in sees it, saying nothing of its project: the key of its link, which version of its questions these are, and the HTML above them.</summary>
public sealed record OpenFormView(long Id, Guid Key, int Version, string Name, string IntroductionHtml, IReadOnlyList<FormQuestionView> Questions)
{
    /// <summary>The task it is filled in on; null for one that makes a task.</summary>
    public FilledTask? Task { get; init; }

    /// <summary>The Form <paramref name="form" /> with its introduction shown as <paramref name="introductionHtml" />.</summary>
    public static OpenFormView From(Form form, string introductionHtml) => new(form.Id, form.LinkKey, form.Version, form.Name, introductionHtml, FormQuestionView.ListOf(form));

    /// <summary>The Form as it is filled in on <paramref name="task" />, which keeps its name.</summary>
    public OpenFormView On(FilledTask task) => this with { Task = task, Questions = Questions.Where(question => question.Fills != FormAnswerPlace.Name).ToList() };
}
