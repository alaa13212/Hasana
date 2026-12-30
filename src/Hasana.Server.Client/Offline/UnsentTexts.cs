using System.Globalization;
using System.Text.Json;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Domain.Comments;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Descriptions;

namespace Hasana.Server.Client.Offline;

internal sealed class UnsentTexts(IBrowserStorage storage, IWrittenTexts texts, ILogger<UnsentTexts> logger) : IUnsentTexts
{
    private const string KEYS = "hasana.unsent.";

    public event EventHandler? Changed;

    private readonly Dictionary<UnsentPlace, IUnsentEditor> _editors = new();
    private long? _personId;
    private int _changeCount;
    private bool _isSending;

    public IReadOnlyList<UnsentText> Items { get; private set; } = [];

    public async Task OpenAsync(long personId)
    {
        _personId = personId;
        string own = KeysOf(personId);
        foreach (string key in (await storage.ListAsync(KEYS)).Keys.Where(key => !key.StartsWith(own, StringComparison.Ordinal)))
            await storage.RemoveAsync(key);

        await RefreshAsync();
    }

    public UnsentText? Find(UnsentPlace place) => Items.FirstOrDefault(item => item.Place == place);

    public async Task<bool> KeepAsync(UnsentText text)
    {
        if (_personId is not { } personId)
            return false;

        string stored = JsonSerializer.Serialize(text);
        bool isStored = await storage.SetAsync(KeyOf(personId, text.Place), stored);
        if (_personId == personId)
            Replace(text.Place, text with { Stored = stored });

        return isStored;
    }

    public Task ForgetAsync(UnsentText sent) => ChangeAsync(sent, null);

    public async Task DiscardAsync(UnsentPlace place)
    {
        await RemoveAsync(place);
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
            await RefreshAsync();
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
        int startedFrom = Find(place)?.Over.Version ?? newer.Version;
        SavedDescription settled = text == newer.Description
            ? newer
            : await texts.SaveAsync(place, new DescriptionSave(text, true, new SaveTurn { EditorId = Guid.NewGuid(), Number = 1 }) { Over = new WrittenOver { Version = newer.Version }, StartedFrom = startedFrom });
        await RemoveAsync(place);
        if (_editors.TryGetValue(place, out IUnsentEditor? editor))
            await editor.SettleOnAsync(settled);
    }

    public async Task ClearAsync()
    {
        _personId = null;
        Show([]);
        foreach (string key in (await storage.ListAsync(KEYS)).Keys)
            await storage.RemoveAsync(key);
    }

    private static string KeysOf(long personId) => string.Create(CultureInfo.InvariantCulture, $"{KEYS}{personId}.");

    private static string KeyOf(long personId, UnsentPlace place) => string.Create(CultureInfo.InvariantCulture, $"{KeysOf(personId)}{place.Kind}.{place.ItemId}.{place.HolderId}");

    /// <summary>Sends <paramref name="waiting" /> and notes why Hasana refuses it, if it does; false when there is no connection.</summary>
    private async Task<bool> SendAsync(UnsentText waiting)
    {
        try
        {
            await texts.SaveAsync(waiting.Place, new DescriptionSave(waiting.Text, true, waiting.Turn) { Over = waiting.Over, StartedFrom = waiting.Over.Version });
            await ForgetAsync(waiting);
            return true;
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.NoConnection)
        {
            return false;
        }
        catch (RefusedException refused)
        {
            await ChangeAsync(waiting, waiting with { Reason = refused.Reason });
            return true;
        }
        catch (Exception failure)
        {
            logger.LogWarning(failure, "Offline: a text typed on this device could not be sent and waits for the next time.");
            return true;
        }
    }

    /// <summary>Stores <paramref name="next" /> in place of <paramref name="text" />, or nothing for null, unless other words were stored there since.</summary>
    private async Task ChangeAsync(UnsentText text, UnsentText? next)
    {
        if (_personId is not { } personId)
            return;

        string? stored = next is null ? null : JsonSerializer.Serialize(next);
        bool isChanged = await storage.SwapAsync(new StorageSwap(KeyOf(personId, text.Place), text.Stored ?? JsonSerializer.Serialize(text), stored));
        if (_personId != personId)
            return;

        if (isChanged)
            Replace(text.Place, next is null ? null : next with { Stored = stored });
        else
            await RefreshAsync();
    }

    private async Task RemoveAsync(UnsentPlace place)
    {
        if (_personId is not { } personId)
            return;

        await storage.RemoveAsync(KeyOf(personId, place));
        Replace(place, null);
    }

    /// <summary>Takes in what this and other tabs stored, once nothing is changed meanwhile.</summary>
    private async Task RefreshAsync()
    {
        IReadOnlyList<UnsentText> stored;
        int changeCount;
        do
        {
            changeCount = _changeCount;
            stored = await ReadAsync();
        }
        while (changeCount != _changeCount);

        Show(stored);
    }

    /// <summary>What the person left here that this version can read.</summary>
    private async Task<IReadOnlyList<UnsentText>> ReadAsync()
    {
        if (_personId is not { } personId)
            return [];

        IReadOnlyDictionary<string, string> stored = await storage.ListAsync(KeysOf(personId));
        return stored.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => Read(pair.Value)).OfType<UnsentText>().ToList();
    }

    private UnsentText? Read(string stored)
    {
        try
        {
            return JsonSerializer.Deserialize<UnsentText>(stored) is { } text ? text with { Stored = stored } : null;
        }
        catch (JsonException failure)
        {
            logger.LogWarning(failure, "Offline: a text stored on this device cannot be read and stays there.");
            return null;
        }
    }

    /// <summary>Lists <paramref name="text" />, or nothing for null, for <paramref name="place" />.</summary>
    private void Replace(UnsentPlace place, UnsentText? text)
    {
        List<UnsentText> items = Items.Where(item => item.Place != place).ToList();
        if (text is not null)
            items.Add(text);

        Show(items);
    }

    private void Show(IReadOnlyList<UnsentText> items)
    {
        _changeCount++;
        Items = items;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>An open editor's hold on its text, which <paramref name="release" /> ends.</summary>
    private sealed class HeldText(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}
