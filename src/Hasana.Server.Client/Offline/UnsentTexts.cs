using System.Text.Json;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Domain.Comments;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Descriptions;

namespace Hasana.Server.Client.Offline;

internal sealed class UnsentTexts(IBrowserStorage storage, IWrittenTexts texts) : IUnsentTexts
{
    private const string KEY = "hasana.unsent";

    public event EventHandler? Changed;

    private readonly Dictionary<UnsentPlace, IUnsentEditor> _editors = new();
    private long? _personId;
    private bool _isSending;

    public IReadOnlyList<UnsentText> Items { get; private set; } = [];

    public async Task OpenAsync(long personId)
    {
        _personId = personId;
        IReadOnlyList<UnsentText> stored = await ReadAsync();
        if (stored.Count == 0)
            await storage.RemoveAsync(KEY);

        Show(stored);
    }

    public UnsentText? Find(UnsentPlace place) => Items.FirstOrDefault(item => item.Place == place);

    public Task<bool> KeepAsync(UnsentText text) => ChangeAsync(items => [.. items.Where(item => item.Place != text.Place), text]);

    public Task ForgetAsync(UnsentPlace place) => Find(place) is null ? Task.CompletedTask : ChangeAsync(items => items.Where(item => item.Place != place).ToList());

    public async Task DiscardAsync(UnsentPlace place)
    {
        await ForgetAsync(place);
        if (_editors.TryGetValue(place, out IUnsentEditor? editor))
            await editor.SettleOnAsync(null);
    }

    public IDisposable Hold(UnsentPlace place, IUnsentEditor editor)
    {
        _editors[place] = editor;
        return new HeldText(() =>
        {
            if (_editors.GetValueOrDefault(place) == editor)
                _editors.Remove(place);
        });
    }

    public async Task SendAsync()
    {
        if (_isSending || _personId is null)
            return;

        _isSending = true;
        try
        {
            Show(await ReadAsync());
            foreach (UnsentText waiting in Items.Where(item => item.Reason is null).ToList())
            {
                if (_editors.TryGetValue(waiting.Place, out IUnsentEditor? editor))
                    await editor.SaveAsync();
                else if (!await SendAsync(waiting))
                    return;
            }
        }
        finally
        {
            _isSending = false;
        }
    }

    public async Task SettleAsync(PickedText picked)
    {
        (UnsentPlace place, string text, SavedDescription newer) = picked;
        SavedDescription settled = text == newer.Description
            ? newer
            : await texts.SaveAsync(place, new DescriptionSave(text, true, new SaveTurn { EditorId = Guid.NewGuid(), Number = 1 }) { Over = new WrittenOver { Version = newer.Version } });
        await ForgetAsync(place);
        if (_editors.TryGetValue(place, out IUnsentEditor? editor))
            await editor.SettleOnAsync(settled);
    }

    public async Task ClearAsync()
    {
        _personId = null;
        await storage.RemoveAsync(KEY);
        Show([]);
    }

    /// <summary>Sends <paramref name="waiting" /> and notes why Hasana refuses it, if it does; false when Hasana did not answer.</summary>
    private async Task<bool> SendAsync(UnsentText waiting)
    {
        try
        {
            await texts.SaveAsync(waiting.Place, new DescriptionSave(waiting.Text, true, waiting.Turn) { Over = waiting.Over });
            await ForgetAsync(waiting.Place);
            return true;
        }
        catch (RefusedException refused) when (refused.Reason != Refusal.NoConnection)
        {
            await KeepAsync(waiting with { Reason = refused.Reason });
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Changes what is stored, taking in what another tab stored meanwhile; whether the browser took it.</summary>
    private async Task<bool> ChangeAsync(Func<IReadOnlyList<UnsentText>, IReadOnlyList<UnsentText>> change)
    {
        if (_personId is not { } personId)
            return false;

        IReadOnlyList<UnsentText> items = change(await ReadAsync());
        bool isStored = true;
        if (items.Count == 0)
            await storage.RemoveAsync(KEY);
        else
            isStored = await storage.SetAsync(KEY, JsonSerializer.Serialize(new UnsentTextList(personId, items)));

        Show(items);
        return isStored;
    }

    /// <summary>What the person left here; nothing when somebody else did.</summary>
    private async Task<IReadOnlyList<UnsentText>> ReadAsync() =>
        await storage.GetAsync(KEY) is { } stored && JsonSerializer.Deserialize<UnsentTextList>(stored) is { } list && list.PersonId == _personId ? list.Items : [];

    private void Show(IReadOnlyList<UnsentText> items)
    {
        Items = items;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>An open editor's hold on its text, which <paramref name="release" /> ends.</summary>
    private sealed class HeldText(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}
