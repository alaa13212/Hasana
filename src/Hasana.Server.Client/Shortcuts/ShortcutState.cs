namespace Hasana.Server.Client.Shortcuts;

/// <summary><see cref="IShortcuts" /> kept while the app is open.</summary>
internal sealed class ShortcutState : IShortcuts
{
    public event EventHandler? Changed;

    public event EventHandler<string>? Said;

    public bool HasLetters { get; private set; } = true;

    public bool IsMac { get; private set; }

    public IShortcutRows? Rows { get; private set; }

    public void TurnLetters(bool isOn)
    {
        HasLetters = isOn;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Recognise(bool isMac)
    {
        IsMac = isMac;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Follow(IShortcutRows rows) => Rows = rows;

    public void Leave(IShortcutRows rows)
    {
        if (Rows == rows)
            Rows = null;
    }

    public void Say(string words) => Said?.Invoke(this, words);
}
