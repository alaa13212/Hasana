using Hasana.Application.Tasks;
using Hasana.Server.Client.Shortcuts;

namespace Hasana.Server.Client.Palette;

/// <summary>What the Command palette acts on: the task open in the pane, and the highlighted row unless that shows another task.</summary>
internal sealed record PaletteTarget(IShortcutTask? Open, IMenuRows? Rows, ShortcutTarget? Row)
{
    /// <summary>What is selected, which is acted on in place of the task and the row; null while nothing is.</summary>
    public ISelectedRows? Selected { get; private init; }

    /// <summary>Whether the row's own menu shows the actions, which opens the task in another tab too.</summary>
    public bool IsInRowMenu { get; private init; }

    /// <summary>What the row whose menu shows tells of its task; null for one that tells too little, and outside such a menu.</summary>
    public ToldTask? Told => IsInRowMenu ? Row?.Told : null;

    /// <summary>The id of the task to act on; null for none.</summary>
    public long? TaskId => Open?.TaskId ?? Row?.TaskId;

    /// <summary>What <paramref name="shortcuts" /> act on now.</summary>
    public static PaletteTarget Of(IShortcuts shortcuts)
    {
        IShortcutTask? open = shortcuts.OpenTask;
        ShortcutTarget? row = shortcuts.Rows?.Current;
        return new PaletteTarget(open, shortcuts.Rows, open is not null && row?.TaskId != open.TaskId ? null : row) { Selected = shortcuts.Rows?.Selected };
    }

    /// <summary>What the menu of <paramref name="rows" /> acts on: what is selected, else the highlighted row, in the pane when <paramref name="open" /> is its task.</summary>
    public static PaletteTarget On(IMenuRows rows, IShortcutTask? open) =>
        new(open is not null && open.TaskId == rows.Current?.TaskId ? open : null, rows, rows.Current) { Selected = rows.Selected, IsInRowMenu = true };

    /// <summary>Whether the menu of the row shows <paramref name="action" /> before the task is read, so that it keeps its place after that; everywhere else always true.</summary>
    public bool IsShownUnread(TaskAction action) =>
        Told is { } told ? action.IsKnownFrom(told) : Open is not null || !IsInRowMenu || action.FixedNameKey is not null;

    /// <summary>Runs <paramref name="action" /> in the pane, or on the highlighted row while no pane is open, where the task stands as <paramref name="standing" /> says; null while it is not read.</summary>
    public Task ActAsync(TaskAction action, TaskStanding? standing) => Open?.ActAsync(action) ?? Rows!.ActAsync(action, standing);
}
