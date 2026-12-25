using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>An open Form as whoever fills it in sees it, saying nothing of its project: the key of its link, which version of its questions these are, and the HTML above them.</summary>
public sealed record OpenFormView(long Id, Guid Key, int Version, string Name, string IntroductionHtml, IReadOnlyList<FormQuestionView> Questions)
{
    /// <summary>How much of it is shown at once.</summary>
    public FormPace Pace { get; init; }

    /// <summary>The task it is filled in on; null for one that makes a task.</summary>
    public FilledTask? Task { get; init; }

    /// <summary>The Form <paramref name="form" /> with its introduction shown as <paramref name="introductionHtml" />.</summary>
    public static OpenFormView From(Form form, string introductionHtml) => new(form.Id, form.LinkKey, form.Version, form.Name, introductionHtml, FormQuestionView.ListOf(form)) { Pace = form.Pace };

    /// <summary>The Form as <paramref name="content" /> would have it with its introduction shown as <paramref name="introductionHtml" />, its ids standing for the saved Form's.</summary>
    public static OpenFormView Of(FormContentForm content, string introductionHtml) =>
        new(content.FormId, Guid.Empty, content.Saves, content.Name.Trim(), introductionHtml, FormQuestionView.ListOf(content)) { Pace = content.Pace };

    /// <summary>The Form as it is filled in on <paramref name="task" />, which keeps its name, all at once.</summary>
    public OpenFormView On(FilledTask task) => this with { Task = task, Pace = FormPace.OnePage, Questions = Questions.Where(question => question.Fills != FormAnswerPlace.Name).ToList() };
}
