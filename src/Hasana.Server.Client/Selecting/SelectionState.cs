using Hasana.Application.Selections;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Shortcuts;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Selecting;

/// <summary><see cref="ISelection" /> kept while the app is open.</summary>
internal sealed class SelectionState(IShortcuts shortcuts, IStringLocalizer<Strings> localizer) : ISelection
{
    public event EventHandler? Changed;

    private object? _page;
    private IReadOnlyList<ShortcutTarget> _rows = [];

    /// <summary>The element id of the row a range starts from; null before one is picked.</summary>
    private string? _anchorId;

    /// <summary>What was selected before the range from the anchor.</summary>
    private HashSet<string> _keptKeys = [];

    public IReadOnlyList<ShortcutTarget> Rows { get; private set; } = [];

    public IReadOnlyList<long> TaskIds { get; private set; } = [];

    public Task Renames { get; private set; } = Task.CompletedTask;

    public IReadOnlyList<long> MovingWith(long taskId) => TaskIds.Contains(taskId) ? TaskIds : [taskId];

    public bool Has(ShortcutTarget row) => Rows.Any(selected => selected.SelectionKey == row.SelectionKey);

    public async Task RenameAsync(Func<Task> save)
    {
        TaskCompletionSource saved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Renames = Task.WhenAll(Renames, saved.Task);
        try
        {
            await save();
        }
        finally
        {
            saved.SetResult();
        }
    }

    public void Show(object page, IReadOnlyList<ShortcutTarget> rows)
    {
        if (_page != page)
            Clear();

        _page = page;
        _rows = rows.Where(row => row.IsSelectable).ToList();
        _keptKeys.IntersectWith(_rows.Select(row => row.SelectionKey!));
        Take(SelectedKeys());
    }

    public void Leave(object page)
    {
        if (_page != page)
            return;

        Clear();
        _page = null;
        _rows = [];
    }

    public void Toggle(RowPick pick)
    {
        if (RowOf(pick.ElementId) is not { } row)
            return;

        HashSet<string> taken = SelectedKeys();
        if (taken.Count == 0 && RowOf(pick.CurrentElementId) is { } current && current.SelectionKey != row.SelectionKey)
            taken.Add(current.SelectionKey!);

        if (!taken.Remove(row.SelectionKey!))
            AddUpToLimit(taken, [row]);

        _anchorId = row.ElementId;
        _keptKeys = taken;
        Take(taken);
    }

    public void ExtendTo(RowPick pick)
    {
        if (RowOf(pick.ElementId) is not { } row)
            return;

        if (Rows.Count == 0 || RowOf(_anchorId) is null)
        {
            _anchorId = (RowOf(pick.CurrentElementId) ?? row).ElementId;
            _keptKeys = SelectedKeys();
        }

        int from = PlaceOf(_anchorId);
        int to = PlaceOf(row.ElementId);
        IEnumerable<ShortcutTarget> range = _rows.Skip(Math.Min(from, to)).Take(Math.Abs(to - from) + 1);
        HashSet<string> taken = _keptKeys.ToHashSet();
        AddUpToLimit(taken, to < from ? range.Reverse() : range);
        Take(taken);
    }

    public void SelectGroup(string group)
    {
        HashSet<string> taken = SelectedKeys();
        AddUpToLimit(taken, _rows.Where(row => row.Group == group));
        _anchorId = null;
        _keptKeys = taken;
        Take(taken);
    }

    public void Clear()
    {
        _anchorId = null;
        _keptKeys = [];
        Take([]);
    }

    /// <summary>Adds <paramref name="rows" /> in turn, and stops with a word to the person once a Selection holds no more.</summary>
    private void AddUpToLimit(HashSet<string> taken, IEnumerable<ShortcutTarget> rows)
    {
        foreach (ShortcutTarget row in rows)
        {
            if (taken.Contains(row.SelectionKey!))
                continue;

            if (taken.Count == SelectionLimits.MAX_COUNT)
            {
                shortcuts.Say(localizer[row.IsItem ? "InboxSelectionIsFull" : "SelectionIsFull", SelectionLimits.MAX_COUNT]);
                return;
            }

            taken.Add(row.SelectionKey!);
        }
    }

    private void Take(HashSet<string> taken)
    {
        List<ShortcutTarget> rows = _rows.Where(row => taken.Contains(row.SelectionKey!)).DistinctBy(row => row.SelectionKey).ToList();
        bool isSame = rows.Select(row => row.SelectionKey).SequenceEqual(Rows.Select(row => row.SelectionKey));
        Rows = rows;
        if (isSame)
            return;

        TaskIds = rows.Where(row => row.IsTask).Select(row => row.Id).ToList();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private HashSet<string> SelectedKeys() => Rows.Select(row => row.SelectionKey!).ToHashSet();

    private ShortcutTarget? RowOf(string? elementId) => _rows.FirstOrDefault(row => row.ElementId == elementId);

    private int PlaceOf(string? elementId) => _rows.ToList().FindIndex(row => row.ElementId == elementId);
}
