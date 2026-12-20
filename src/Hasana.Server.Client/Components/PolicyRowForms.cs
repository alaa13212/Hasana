using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>The forms a Team policies section keeps open: one per row being changed, and one for the row being added.</summary>
public sealed class PolicyRowForms<TRow, TForm>(Func<TRow, long> idOf, Func<TRow, TForm> fill) where TForm : class, new()
{
    private readonly Dictionary<long, TForm> _changing = new();
    private TForm _adding = new();

    /// <summary>The form that changes <paramref name="row" />, filled from it when first asked for.</summary>
    public TForm For(TRow row) => _changing.TryGetValue(idOf(row), out TForm? form) ? form : _changing[idOf(row)] = fill(row);

    /// <summary>The form that adds a row, seated by <paramref name="seat" />.</summary>
    public TForm New(Action<TForm> seat)
    {
        seat(_adding);
        return _adding;
    }

    /// <summary>Drops the form that changes <paramref name="row" />.</summary>
    public void Forget(TRow row) => _changing.Remove(idOf(row));

    /// <summary>Drops every form that changes a row, after one was saved, then tells <paramref name="changed" />.</summary>
    public Task SavedAsync(EventCallback changed)
    {
        _changing.Clear();
        return changed.InvokeAsync();
    }

    /// <summary>Starts the form that adds a row afresh, after one was added, then tells <paramref name="changed" />.</summary>
    public Task AddedAsync(EventCallback changed)
    {
        _adding = new TForm();
        return changed.InvokeAsync();
    }
}
