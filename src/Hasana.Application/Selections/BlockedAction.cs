namespace Hasana.Application.Selections;

/// <summary>An action the Selection refuses and the tasks that stop it, at least one.</summary>
public sealed record BlockedAction(SelectionAction Action, IReadOnlyList<BlockingTask> Tasks)
{
    /// <summary>The refused ones among the actions of <paramref name="blocking" />, each with the tasks in its way.</summary>
    public static IReadOnlyList<BlockedAction> ListOf(IReadOnlyDictionary<SelectionAction, IReadOnlyList<BlockingTask>> blocking) =>
        blocking.Where(action => action.Value.Count > 0).Select(action => new BlockedAction(action.Key, action.Value)).ToList();
}
