namespace Hasana.Server.Client.Navigation;

/// <summary><see cref="IInboxCount" /> kept while the app is open.</summary>
internal sealed class InboxCount : IInboxCount
{
    public event EventHandler? Changed;

    public int NewCount { get; private set; }

    public void Show(int count)
    {
        if (count == NewCount)
            return;

        NewCount = count;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
