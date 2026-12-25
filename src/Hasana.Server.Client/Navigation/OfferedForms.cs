using Hasana.Application.Forms;

namespace Hasana.Server.Client.Navigation;

internal sealed class OfferedForms(IFormService forms, TimeProvider clock, ILogger<OfferedForms> logger) : IOfferedForms
{
    public event EventHandler? Changed;

    private int _lastRead;

    public bool HasAny { get; private set; }

    public async Task LoadAsync()
    {
        int read = ++_lastRead;
        using CancellationTokenSource limit = new(IOfferedForms.READ_LIMIT, clock);
        try
        {
            bool hasAny = await forms.HasOfferedFormsAsync(limit.Token).WaitAsync(limit.Token);
            if (read != _lastRead || hasAny == HasAny)
                return;

            HasAny = hasAny;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Navigation: reading whether any team offers a form failed or timed out; keeping what was read before.");
            return;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
