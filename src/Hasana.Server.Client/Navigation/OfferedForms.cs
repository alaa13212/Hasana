using Hasana.Application.Forms;

namespace Hasana.Server.Client.Navigation;

internal sealed class OfferedForms(IFormService forms, ILogger<OfferedForms> logger) : IOfferedForms
{
    public event EventHandler? Changed;

    public bool HasAny { get; private set; }

    public async Task LoadAsync()
    {
        try
        {
            bool hasAny = await forms.HasOfferedFormsAsync(CancellationToken.None);
            if (hasAny == HasAny)
                return;

            HasAny = hasAny;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Navigation: reading whether any team offers a form failed.");
            return;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
