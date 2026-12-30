namespace Hasana.Server.Client.Components;

/// <summary>What a pane or a page holds that asks before it is lost, asked about once when the whole pane goes.</summary>
public sealed class LeaveGuards
{
    private readonly List<LeaveUnsaved> _guards = [];

    /// <summary>Whether something unsaved is still on the page that the person did not agree to lose.</summary>
    public bool HasUnsaved => _guards.Exists(guard => guard.IsKept);

    public void Add(LeaveUnsaved guard) => _guards.Add(guard);

    public void Remove(LeaveUnsaved guard) => _guards.Remove(guard);

    /// <summary>Runs <paramref name="leave" />, which takes the pane off the page, once everything in it is saved or the person agrees to lose what is not.</summary>
    public async Task AskBeforeAsync(Func<Task> leave)
    {
        List<LeaveUnsaved> unsaved = [];
        foreach (LeaveUnsaved guard in _guards.ToList())
        {
            if (!await guard.IsNothingLostAsync())
                unsaved.Add(guard);
        }

        Func<Task> leaveAll = unsaved.Aggregate(leave, (inner, guard) => () => guard.LeaveAsync(inner));
        if (unsaved.Count == 0)
            await leaveAll();
        else
            await (unsaved.Find(guard => guard.Settle is null) ?? unsaved[0]).AskAsync(leaveAll);
    }
}
