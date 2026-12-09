using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Forms;

/// <summary>A form's trip to the server: whether it is on its way, and what it was refused for.</summary>
public sealed class FormSubmission
{
    public bool IsSending { get; private set; }

    /// <summary>What the form or the server refused the last submission for; empty when it was accepted.</summary>
    public IReadOnlyCollection<Refusal> Refusals { get; private set; } = [];

    /// <summary>
    ///     Sends the form with <paramref name="send" /> unless <paramref name="ownRefusals" /> already refuse it;
    ///     true when the server accepted it.
    /// </summary>
    public async Task<bool> SendAsync(Func<Task> send, IReadOnlyCollection<Refusal>? ownRefusals = null)
    {
        Refusals = ownRefusals ?? [];
        if (Refusals.Count > 0)
            return false;

        IsSending = true;
        try
        {
            await send();
            return true;
        }
        catch (RefusedException refused)
        {
            Refusals = [refused.Reason];
            return false;
        }
        finally
        {
            IsSending = false;
        }
    }
}
