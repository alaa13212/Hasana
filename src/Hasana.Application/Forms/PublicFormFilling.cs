using Hasana.Application.Validation;

namespace Hasana.Application.Forms;

/// <summary>A Public form being filled in on <paramref name="today" /> by someone without an account: who they are, then their answers, all checked together.</summary>
public sealed class PublicFormFilling(PublicFormView form, DateOnly today) : ICompositeForm
{
    /// <summary>The name and email they give.</summary>
    public SenderContact Contact { get; } = new(form.NameAsk, form.EmailAsk);

    /// <summary>The answers they give.</summary>
    public FormFilling Answers { get; } = new(form.Form, today);

    IEnumerable<object> ICompositeForm.Parts => ((ICompositeForm)Answers).Parts.Prepend(Contact);

    /// <summary>Takes over what was filled in at <paramref name="earlier" />, the Form as it was.</summary>
    public void KeepAnswersOf(PublicFormFilling earlier)
    {
        Contact.Take(earlier.Contact.ToSent());
        Answers.KeepAnswersOf(earlier.Answers);
    }

    /// <summary>Takes what was <paramref name="kept" /> of an earlier filling, less answers the Form no longer asks for.</summary>
    public void Restore(PublicFormSubmission kept)
    {
        Contact.Take(kept.Contact);
        Answers.Restore(kept.Answers.Answers);
    }

    /// <summary>What was filled in, to be sent.</summary>
    public PublicFormSubmission ToSubmission() => new() { Answers = Answers.ToSubmission(), Contact = Contact.ToSent() };
}
