namespace Hasana.Application.Selections;

/// <summary>An action the Selection refuses and the tasks that stop it, at least one.</summary>
public sealed record BlockedAction(SelectionAction Action, IReadOnlyList<BlockingTask> Tasks);
