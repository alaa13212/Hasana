using Hasana.Server.Client.Shortcuts;

namespace Hasana.Server.Client.Palette;

/// <summary>What the Command palette acts on: the task open in the pane, and the highlighted row unless that shows another task.</summary>
internal sealed record PaletteTarget(IShortcutTask? Open, IShortcutRows? Rows, ShortcutTarget? Row)
{
    /// <summary>The id of the task to act on; null for none.</summary>
    public long? TaskId => Open?.TaskId ?? Row?.TaskId;

    /// <summary>What <paramref name="shortcuts" /> act on now.</summary>
    public static PaletteTarget Of(IShortcuts shortcuts)
    {
        IShortcutTask? open = shortcuts.OpenTask;
        ShortcutTarget? row = shortcuts.Rows?.Current;
        return new PaletteTarget(open, shortcuts.Rows, open is not null && row?.TaskId != open.TaskId ? null : row);
    }

    /// <summary>Runs <paramref name="action" /> in the pane, or on the highlighted row while no pane is open.</summary>
    public Task ActAsync(TaskAction action) => Open?.ActAsync(action) ?? Rows!.ActAsync(action);
}
