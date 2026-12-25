namespace Hasana.Server.Client.Shortcuts;

/// <summary>An action of a row itself that a Shortcut runs, such as archiving an item of the Inbox.</summary>
public sealed record RowAction(Shortcut Shortcut, Func<Task> RunAsync)
{
    /// <summary>Whether the row offers the action to the person now.</summary>
    public bool IsAllowed { get; init; } = true;
}
