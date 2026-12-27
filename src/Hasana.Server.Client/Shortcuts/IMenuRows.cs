namespace Hasana.Server.Client.Shortcuts;

/// <summary>Rows whose menu acts on one of them or on all that are selected.</summary>
public interface IMenuRows
{
    /// <summary>The row acted on; null for none.</summary>
    ShortcutTarget? Current { get; }

    /// <summary>What is acted on in place of one row; null while nothing is selected, or only the task that is acted on anyway.</summary>
    ISelectedRows? Selected { get; }

    /// <summary>Runs the action of <paramref name="shortcut" /> on <see cref="Selected" />, else on <see cref="Current" />, in the pane when it asks for an answer, or says that the person may not.</summary>
    Task ActAsync(Shortcut shortcut);

    /// <summary>Runs <paramref name="action" /> on the task of <see cref="Current" />, as <see cref="ActAsync(Shortcut)" /> does while nothing is selected; <paramref name="known" /> is how the task was just read to stand, null to read it first.</summary>
    Task ActAsync(TaskAction action, TaskStanding? known);
}
