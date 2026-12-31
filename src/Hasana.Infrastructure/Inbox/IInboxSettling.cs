namespace Hasana.Infrastructure.Inbox;

/// <summary>Makes Inbox items about a task, a broken Rule or a Daily check that cannot run stop being new for everyone told, in the transaction that changes the task, the Rule or the Daily check in a way that deals with them; items about an assignment stay new when somebody other than the assignee closes the task, items that keep a mention behind them stay new, and reminders of Status updates, goals and Target finishes stay as they are.</summary>
internal interface IInboxSettling
{
    /// <summary>Notes the tasks, Rules and Daily checks the save about to be made may settle something of.</summary>
    void Note();

    /// <summary>Marks the new items of the noted tasks, Rules and Daily checks seen that the change dealt with. Answers whether it marked any.</summary>
    Task<bool> SettleNotedAsync(CancellationToken cancellationToken);

    /// <summary>Forgets what was noted, for a transaction that begins or does not commit.</summary>
    void Forget();
}
