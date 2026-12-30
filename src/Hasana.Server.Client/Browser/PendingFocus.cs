namespace Hasana.Server.Client.Browser;

/// <summary>The element that gets focus once what holds it has rendered.</summary>
internal sealed class PendingFocus
{
    private string? _elementId;
    private (string ListId, int Place)? _row;

    /// <summary>Asks for focus on the element with <paramref name="elementId" />; null asks for none.</summary>
    public void Ask(string? elementId) => _elementId = elementId;

    /// <summary>Asks for focus on the row at <paramref name="place" /> of the list with <paramref name="listId" />.</summary>
    public void AskRow(string listId, int place) => _row = (listId, place);

    /// <summary>Gives the focus asked for, once.</summary>
    public async Task GiveAsync(IBrowserElements elements)
    {
        if (_row is { } row)
        {
            _row = null;
            await elements.FocusRowAsync(row.ListId, row.Place);
        }

        if (_elementId is not { } elementId)
            return;

        _elementId = null;
        await elements.FocusAsync(elementId);
    }
}
