namespace Hasana.Server.Client.Offline;

/// <summary><see cref="IConnection" /> as the calls of this page find it.</summary>
public sealed class Connection(TimeProvider clock) : IConnection
{
    public event EventHandler? Changed;

    public event EventHandler? Answered;

    public bool IsOffline { get; private set; }

    public DateTimeOffset? AnsweredAt { get; private set; }

    public void Answer()
    {
        AnsweredAt = clock.GetUtcNow();
        Turn(false);
        Answered?.Invoke(this, EventArgs.Empty);
    }

    public void Lose() => Turn(true);

    private void Turn(bool isOffline)
    {
        if (IsOffline == isOffline)
            return;

        IsOffline = isOffline;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
