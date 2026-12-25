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
    private HashSet<long> _keptIds = [];

    public IReadOnlyList<long> TaskIds { get; private set; } = [];

    public Task Renames { get; private set; } = Task.CompletedTask;

    public bool IsDraggedWith(long taskId) => TaskIds.Count > 1 && TaskIds.Contains(taskId);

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
        _rows = rows.Where(row => row.IsTask).ToList();
        _keptIds.IntersectWith(_rows.Select(row => row.Id));
        Take(TaskIds.ToHashSet());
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

        HashSet<long> taken = TaskIds.ToHashSet();
        if (taken.Count == 0 && RowOf(pick.CurrentElementId) is { } current && current.Id != row.Id)
            taken.Add(current.Id);

        if (!taken.Remove(row.Id))
            AddUpToLimit(taken, [row]);

        _anchorId = row.ElementId;
        _keptIds = taken;
        Take(taken);
    }

    public void ExtendTo(RowPick pick)
    {
        if (RowOf(pick.ElementId) is not { } row)
            return;

        if (TaskIds.Count == 0 || RowOf(_anchorId) is null)
        {
            _anchorId = (RowOf(pick.CurrentElementId) ?? row).ElementId;
            _keptIds = TaskIds.ToHashSet();
        }

        int from = PlaceOf(_anchorId);
        int to = PlaceOf(row.ElementId);
        IEnumerable<ShortcutTarget> range = _rows.Skip(Math.Min(from, to)).Take(Math.Abs(to - from) + 1);
        HashSet<long> taken = _keptIds.ToHashSet();
        AddUpToLimit(taken, to < from ? range.Reverse() : range);
        Take(taken);
    }

    public void SelectGroup(string group)
    {
        HashSet<long> taken = TaskIds.ToHashSet();
        AddUpToLimit(taken, _rows.Where(row => row.Group == group));
        _anchorId = null;
        _keptIds = taken;
        Take(taken);
    }

    public void Clear()
    {
        _anchorId = null;
        _keptIds = [];
        Take([]);
    }

    /// <summary>Adds the tasks of <paramref name="rows" /> in turn, and stops with a word to the person once a Selection holds no more.</summary>
    private void AddUpToLimit(HashSet<long> taken, IEnumerable<ShortcutTarget> rows)
    {
        foreach (ShortcutTarget row in rows)
        {
            if (taken.Contains(row.Id))
                continue;

            if (taken.Count == SelectionLimits.MAX_TASKS)
            {
                shortcuts.Say(localizer["SelectionIsFull", SelectionLimits.MAX_TASKS]);
                return;
            }

            taken.Add(row.Id);
        }
    }

    private void Take(HashSet<long> taken)
    {
        List<long> ids = _rows.Select(row => row.Id).Where(taken.Contains).Distinct().ToList();
        if (ids.SequenceEqual(TaskIds))
            return;

        TaskIds = ids;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private ShortcutTarget? RowOf(string? elementId) => _rows.FirstOrDefault(row => row.ElementId == elementId);

    private int PlaceOf(string? elementId) => _rows.ToList().FindIndex(row => row.ElementId == elementId);
}
