namespace Hasana.Infrastructure.Inbox;

/// <summary>Makes Inbox items stop being new for everyone told once what they ask is dealt with, by the recipient or another, in the transaction that deals with it.</summary>
internal interface IInboxSettling
{
    /// <summary>Notes the tasks and Rules the save about to be made may settle something of.</summary>
    void Note();

    /// <summary>Marks the new items of the noted tasks and Rules seen that wait for nobody any more. Answers whether it marked any.</summary>
    Task<bool> SettleNotedAsync(CancellationToken cancellationToken);

    /// <summary>Forgets what was noted, for a transaction that begins or does not commit.</summary>
    void Forget();
}
