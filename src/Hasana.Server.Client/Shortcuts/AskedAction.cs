namespace Hasana.Server.Client.Shortcuts;

/// <summary>An action the person asks for on a task that stands as <paramref name="Standing" /> shows it.</summary>
public sealed record AskedAction(TaskAction Action, TaskStanding Standing)
{
    /// <summary>Says, while the action shows already, whether the task still allows it, without which nothing is sent; null to send it at once.</summary>
    public Func<Task<bool>>? ConfirmAsync { get; init; }
}
