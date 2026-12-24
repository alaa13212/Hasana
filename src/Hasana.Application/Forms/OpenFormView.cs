using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>An open Form as anyone signed in fills it in, saying nothing of its project: which version of its questions these are, and the HTML above them.</summary>
public sealed record OpenFormView(long Id, int Version, string Name, string IntroductionHtml, IReadOnlyList<FormQuestionView> Questions)
{
    /// <summary>The Form <paramref name="form" /> with its introduction shown as <paramref name="introductionHtml" />.</summary>
    public static OpenFormView From(Form form, string introductionHtml) => new(form.Id, form.Version, form.Name, introductionHtml, FormQuestionView.ListOf(form));
}
