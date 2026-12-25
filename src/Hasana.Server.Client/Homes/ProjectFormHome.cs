using Hasana.Application.Forms;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Homes;

/// <summary>The project with <paramref name="projectId" />, as what a Form belongs to.</summary>
internal sealed class ProjectFormHome(long projectId, IFormService forms) : IFormHome
{
    public async Task<EditedForm> ReadAsync(long formId, CancellationToken cancellationToken)
    {
        FormBuilderView form = await forms.GetFormAsync(formId, cancellationToken);
        return form.Project.Id == projectId ? EditedForm.From(form) : throw new RefusedException(Refusal.UnknownForm);
    }

    /// <summary>Saves the Form, and has its new questions and options take the ids they were given.</summary>
    public async Task<int> SaveAsync(FormContentForm content, int version)
    {
        List<FormQuestionForm> sent = content.Questions.ToList();
        content.Saves = version;
        SavedForm saved = await forms.SaveFormAsync(content, CancellationToken.None);
        foreach ((FormQuestionForm question, SavedFormQuestion ids) in sent.Zip(saved.Questions))
            question.Take(ids);

        return saved.Saves;
    }

    public Task SetOfferedAsync(long formId, bool isOffered) => forms.SetOfferedAsync(new FormOfferForm { FormId = formId, IsOffered = isOffered }, CancellationToken.None);
}
