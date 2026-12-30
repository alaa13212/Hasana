namespace Hasana.Infrastructure.Inbox;

/// <summary>Makes Inbox items about a task or a broken Rule stop being new for everyone told, in the transaction that changes the task or the Rule in a way that deals with them; items about an assignment stay new when somebody other than the assignee closes the task, items that keep a mention behind them stay new, and reminders of Status updates, goals and Target finishes stay as they are.</summary>
internal interface IInboxSettling
{
    /// <summary>Notes the tasks and Rules the save about to be made may settle something of.</summary>
    void Note();

    /// <summary>Marks the new items of the noted tasks and Rules seen that the change dealt with. Answers whether it marked any.</summary>
    Task<bool> SettleNotedAsync(CancellationToken cancellationToken);

    /// <summary>Forgets what was noted, for a transaction that begins or does not commit.</summary>
    void Forget();
}
