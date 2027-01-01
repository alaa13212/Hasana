using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Shortcuts;

/// <summary>A key that runs a Shortcut, by the name the browser gives it on an English keyboard.</summary>
public sealed record ShortcutKey(Shortcut Shortcut, string Key)
{
    private const string GO = "g";
    private const string SLASH = "/";

    /// <summary>Every key, the first of a Shortcut's keys being the one its button names. Of two Shortcuts on one key, the first whose reach the page shows runs.</summary>
    public static readonly IReadOnlyList<ShortcutKey> ALL =
    [
        new(Shortcut.OpenPalette, "k") { IsWithControl = true, IsHeardInDialogs = true },
        new(Shortcut.OpenPalette, KeyNames.SHIFT) { After = KeyNames.SHIFT, IsPlainCharacter = true, IsHeardInDialogs = true },
        new(Shortcut.GoToSearch, SLASH) { IsPlainCharacter = true },
        new(Shortcut.ShowList, SLASH) { IsWithControl = true },
        new(Shortcut.ShowList, "?") { IsPlainCharacter = true },
        new(Shortcut.CreateTask, "q") { IsPlainCharacter = true },
        new(Shortcut.Close, KeyNames.ESCAPE),
        new(Shortcut.GoHome, "h") { After = GO, IsPlainCharacter = true },
        new(Shortcut.GoToMyTasks, "m") { After = GO, IsPlainCharacter = true },
        new(Shortcut.GoToInbox, "i") { After = GO, IsPlainCharacter = true },
        new(Shortcut.GoToProjects, "p") { After = GO, IsPlainCharacter = true },
        new(Shortcut.GoToTeams, "t") { After = GO, IsPlainCharacter = true },
        new(Shortcut.NextRow, "j") { IsPlainCharacter = true, Reach = ShortcutReach.Rows },
        new(Shortcut.NextRow, KeyNames.ARROW_DOWN) { Reach = ShortcutReach.Rows },
        new(Shortcut.PreviousRow, "k") { IsPlainCharacter = true, Reach = ShortcutReach.Rows },
        new(Shortcut.PreviousRow, KeyNames.ARROW_UP) { Reach = ShortcutReach.Rows },
        new(Shortcut.ColumnToTheLeft, KeyNames.ARROW_LEFT) { Reach = ShortcutReach.Columns },
        new(Shortcut.ColumnToTheRight, KeyNames.ARROW_RIGHT) { Reach = ShortcutReach.Columns },
        new(Shortcut.OpenRow, KeyNames.ENTER) { Reach = ShortcutReach.HighlightedRow },
        new(Shortcut.MoveRowUp, KeyNames.ARROW_UP) { IsWithControl = true, Reach = ShortcutReach.Rows },
        new(Shortcut.MoveRowDown, KeyNames.ARROW_DOWN) { IsWithControl = true, Reach = ShortcutReach.Rows },
        new(Shortcut.SelectUp, KeyNames.ARROW_UP) { IsWithShift = true, Reach = ShortcutReach.SelectableRows },
        new(Shortcut.SelectUp, "k") { IsWithShift = true, IsPlainCharacter = true, Reach = ShortcutReach.SelectableRows },
        new(Shortcut.SelectDown, KeyNames.ARROW_DOWN) { IsWithShift = true, Reach = ShortcutReach.SelectableRows },
        new(Shortcut.SelectDown, "j") { IsWithShift = true, IsPlainCharacter = true, Reach = ShortcutReach.SelectableRows },
        new(Shortcut.CopySelection, "c") { IsWithControl = true, Reach = ShortcutReach.Selection },
        new(Shortcut.CompleteTask, KeyNames.ENTER) { IsWithControl = true, Reach = ShortcutReach.Task },
        new(Shortcut.AssignTask, "a") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.AssignToMe, "m") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.SetTaskDates, "d") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.DescribeTask, "r") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.CommentOnTask, "c") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.AddSubtask, "s") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.AddSubtaskSection, "n") { IsPlainCharacter = true, Reach = ShortcutReach.OpenTask },
        new(Shortcut.TagTask, "t") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.AddToProject, "p") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.FollowTask, "f") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.OpenFilter, "f") { IsPlainCharacter = true, Reach = ShortcutReach.Filter },
        new(Shortcut.LikeTask, "l") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.HandOffTask, "h") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.AskRequester, "i") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.ForwardTask, "w") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.MergeTask, "b") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.DeclineTask, "x") { IsPlainCharacter = true, Reach = ShortcutReach.Task },
        new(Shortcut.ArchiveItem, "e") { IsPlainCharacter = true, Reach = ShortcutReach.InboxItems },
        new(Shortcut.SnoozeItem, "z") { IsPlainCharacter = true, Reach = ShortcutReach.InboxItems },
        new(Shortcut.RestoreItem, "u") { IsPlainCharacter = true, Reach = ShortcutReach.InboxItems },
    ];

    /// <summary>The key pressed just before this one; null for a key that stands alone.</summary>
    public string? After { get; init; }

    /// <summary>Whether Ctrl is held with the key, or Cmd on a Mac.</summary>
    public bool IsWithControl { get; init; }

    /// <summary>Whether Shift is held with the key; never told of a sign that Shift types.</summary>
    public bool IsWithShift { get; init; }

    /// <summary>Whether the key is a plain letter or sign, or Shift pressed twice, which the switch in the list of Shortcuts stops.</summary>
    public bool IsPlainCharacter { get; init; }

    /// <summary>Whether the key works while a dialog is open and while the person is typing, whatever it types.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public bool IsHeardInDialogs { get; init; }

    /// <summary>What the page must show for the key to do anything.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public ShortcutReach Reach { get; init; }

    /// <summary>Every key of <paramref name="shortcut" />.</summary>
    public static IEnumerable<ShortcutKey> Of(Shortcut shortcut) => ALL.Where(key => key.Shortcut == shortcut);
}
