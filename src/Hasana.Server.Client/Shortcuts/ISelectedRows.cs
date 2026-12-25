namespace Hasana.Server.Client.Shortcuts;

/// <summary>What is selected of the rows on the screen, which Shortcuts and the Command palette act on together.</summary>
public interface ISelectedRows
{
    /// <summary>What the key of the words that count the rows starts with, before its plural form.</summary>
    string CountKey { get; }

    /// <summary>How many rows are selected.</summary>
    int Count { get; }

    /// <summary>Runs what <paramref name="shortcut" /> does on all of them once those before it have ended, or says that it can't be done to several.</summary>
    Task ActAsync(Shortcut shortcut);

    /// <summary>Runs <paramref name="change" />, which changes all of them, once those before it have ended.</summary>
    Task ChangeAsync(Func<Task> change);

    /// <summary>Reads what the person may do to every one of them.</summary>
    Task<IReadOnlyList<SelectionOption>> ReadOptionsAsync();
}
