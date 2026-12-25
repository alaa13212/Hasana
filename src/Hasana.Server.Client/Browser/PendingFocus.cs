namespace Hasana.Server.Client.Browser;

/// <summary>The element that gets focus once what holds it has rendered.</summary>
internal sealed class PendingFocus
{
    private string? _elementId;

    /// <summary>Asks for focus on the element with <paramref name="elementId" />; null asks for none.</summary>
    public void Ask(string? elementId) => _elementId = elementId;

    /// <summary>Gives the focus asked for, once.</summary>
    public async Task GiveAsync(IBrowserElements elements)
    {
        if (_elementId is not { } elementId)
            return;

        _elementId = null;
        await elements.FocusAsync(elementId);
    }
}
