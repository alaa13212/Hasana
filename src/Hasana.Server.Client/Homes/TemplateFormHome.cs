using Hasana.Application.Forms;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Homes;

/// <summary>The project template with <paramref name="templateId" />, as what a Form belongs to.</summary>
internal sealed class TemplateFormHome(long templateId, IProjectTemplatePartService parts) : IFormHome
{
    public async Task<EditedForm> ReadAsync(long formId, CancellationToken cancellationToken)
    {
        TemplateFormDetail form = await parts.GetFormAsync(formId, cancellationToken);
        return form.TemplateId == templateId ? EditedForm.From(form) : throw new RefusedException(Refusal.UnknownTemplatePart);
    }

    public Task<int> SaveAsync(FormContentForm content, int version) => parts.SaveFormAsync(new TemplateFormContentForm { Content = content, Version = version }, CancellationToken.None);

    public Task SetOfferedAsync(long formId, bool isOffered) => parts.SwitchPartAsync(new TemplatePartSwitchForm { PartId = formId, IsOn = isOffered }, CancellationToken.None);
}
