namespace Hasana.Server.Client.Components;

/// <summary>The lists of one page that each draw their rows as these come near the window.</summary>
public sealed class RowLists<TItem>
{
    private readonly List<RowsInView<TItem>> _lists = [];

    public void Join(RowsInView<TItem> list) => _lists.Add(list);

    public void Leave(RowsInView<TItem> list) => _lists.Remove(list);

    /// <summary>Has the row that <paramref name="isSought" /> finds drawn, a few rows at a time, wherever it is; nothing when no list has it.</summary>
    public async Task ReachAsync(Func<TItem, bool> isSought)
    {
        foreach (RowsInView<TItem> list in _lists.ToList())
        {
            if (await list.TryReachAsync(isSought))
                return;
        }
    }
}
