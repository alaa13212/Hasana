using System.Globalization;
using System.Text.Json;
using Hasana.Application.LiveUpdates;

namespace Hasana.Server.Client.Offline;

/// <summary><see cref="IDeviceCopies" /> in the database of the browser.</summary>
public sealed class DeviceCopies(IBrowserCopies browser, TimeProvider clock) : IDeviceCopies
{
    private const string ANSWERED = "answered";

    /// <summary>How long copies stay readable without a connection.</summary>
    public static readonly TimeSpan READABLE_FOR = TimeSpan.FromDays(3);

    /// <summary>How old a copy may get before it is read again; less than an hour, which is how often a page left open stores anew.</summary>
    public static readonly TimeSpan FRESH_FOR = TimeSpan.FromMinutes(55);

    /// <summary>How long the browser has to answer.</summary>
    public static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CONFIRM_EVERY = TimeSpan.FromMinutes(1);

    private Task _settling = Task.CompletedTask;
    private long? _owner;
    private DateTimeOffset? _confirmedAt;
    private bool _isOwnerRead;

    /// <summary>The public answer given while the copies belonged to nobody; null for none.</summary>
    private (string Key, string Text, string Label)? _unowned;

    public int ClearCount { get; private set; }

    public Task<StoredCopy?> FindAsync(StoredRead read) => InTimeAsync(ReadCopyAsync(read), null);

    public async Task<bool> IsFreshAsync(StoredRead read) => (await ReadLabelsAsync([read]))[0] is { } label && label.IsFreshAt(clock.GetUtcNow());

    public async Task KeepAsync(StoredRead read, StoredAnswer answer)
    {
        DateTimeOffset now = clock.GetUtcNow();
        StoredCopy copy = new(now, answer.Json, StoredCopy.CURRENT);
        CopyLabel label = new(now, StoredCopy.CURRENT, answer.Names);
        int clearCount = ClearCount;
        await _settling;
        long? owner = await ReadOwnerAsync();
        string text = JsonSerializer.Serialize(copy);
        string labelText = JsonSerializer.Serialize(label);
        if (owner is null && read.IsPublic)
            _unowned = (read.Key, text, labelText);

        if (owner is { } id && clearCount == ClearCount)
            await browser.SetAsync(new OwnedCopy(read.Key, text, labelText, TextOf(id)));
    }

    public Task ForgetAsync(StoredRead read) => InTimeAsync(browser.RemoveAsync([read.Key]));

    public async Task ConfirmAsync()
    {
        await _settling;
        await MarkAnsweredAsync();
    }

    public Task BelongToAsync(long? personId) => _settling = SettleAsync(_settling, personId);

    public async Task<IReadOnlyList<LiveItem>> ListItemsAsync() => (await ListAsync()).Select(read => read.About).OfType<LiveItem>().Distinct().ToList();

    public async Task<IReadOnlyList<StoredList>> ListListsAsync()
    {
        List<StoredRead> lists = (await ListAsync()).Where(read => read.About is null).ToList();
        return lists.Zip(await ReadLabelsAsync(lists), (read, label) => new StoredList(read, label)).ToList();
    }

    public async Task ForgetAboutAsync(IReadOnlyCollection<LiveItem> items)
    {
        if (items.Count > 0)
            await InTimeAsync(browser.RemoveAsync((await ListAsync()).Where(read => read.About is { } about && items.Contains(about)).Select(read => read.Key).ToList()));
    }

    public Task ClearAsync()
    {
        ClearCount++;
        _owner = null;
        _isOwnerRead = true;
        _confirmedAt = null;
        return InTimeAsync(browser.ClearAsync());
    }

    private static string TextOf(long personId) => personId.ToString(CultureInfo.InvariantCulture);

    /// <summary>The answer of <paramref name="work" />; <paramref name="instead" /> when the browser takes longer than <see cref="PATIENCE" />.</summary>
    private async Task<T> InTimeAsync<T>(Task<T> work, T instead)
    {
        try
        {
            return await work.WaitAsync(PATIENCE, clock);
        }
        catch (TimeoutException)
        {
            return instead;
        }
    }

    /// <summary>Waits for <paramref name="work" />, for no longer than <see cref="PATIENCE" />.</summary>
    private Task InTimeAsync(Task work) => InTimeAsync(EndAsync(work), false);

    private static async Task<bool> EndAsync(Task work)
    {
        await work;
        return true;
    }

    private async Task<StoredCopy?> ReadCopyAsync(StoredRead read) =>
        await IsReadableAsync() && await browser.GetAsync(read.Key) is { } text ? StoredCopy.Read(text) : null;

    /// <summary>The label of the copy of each of <paramref name="reads" />, in their order; null for one with no copy, and for each when the browser does not answer.</summary>
    private async Task<IReadOnlyList<CopyLabel?>> ReadLabelsAsync(IReadOnlyList<StoredRead> reads)
    {
        IReadOnlyList<string?> texts = await InTimeAsync(ReadLabelTextsAsync(reads), []);
        return reads.Select((_, index) => CopyLabel.Read(texts.ElementAtOrDefault(index))).ToList();
    }

    private async Task<IReadOnlyList<string?>> ReadLabelTextsAsync(IReadOnlyList<StoredRead> reads) =>
        await IsReadableAsync() ? await browser.GetLabelsAsync(reads.Select(read => read.Key).ToList()) : [];

    private Task<IReadOnlyList<StoredRead>> ListAsync() => InTimeAsync(ReadListAsync(), []);

    private async Task<IReadOnlyList<StoredRead>> ReadListAsync() =>
        await IsReadableAsync() ? (await browser.ListAsync()).Select(StoredRead.Parse).OfType<StoredRead>().ToList() : [];

    /// <summary>Whether the copies belong to someone and are not too old, once it is settled whose they are.</summary>
    private async Task<bool> IsReadableAsync()
    {
        await _settling;
        return await ReadOwnerAsync() is not null && !await RemoveIfTooOldAsync();
    }

    /// <summary>Has the copies belong to <paramref name="personId" /> once <paramref name="before" /> has ended, unless everything is removed meanwhile.</summary>
    private async Task SettleAsync(Task before, long? personId)
    {
        await before;
        int clearCount = ClearCount;
        bool isOwn = await ReadOwnerAsync() == personId && personId is not null;
        if (clearCount != ClearCount)
            return;

        if (!isOwn)
        {
            await ClearAsync();
            clearCount++;
        }

        if (personId is not { } id || _owner == id || clearCount != ClearCount)
            return;

        _owner = id;
        await browser.MarkAsync(IBrowserCopies.OWNER, TextOf(id));
        await MarkAnsweredAsync();
        if (_unowned is not var (key, text, label))
            return;

        _unowned = null;
        await browser.SetAsync(new OwnedCopy(key, text, label, TextOf(id)));
    }

    private async Task MarkAnsweredAsync()
    {
        DateTimeOffset now = clock.GetUtcNow();
        if (now - _confirmedAt < CONFIRM_EVERY || await ReadOwnerAsync() is null)
            return;

        _confirmedAt = now;
        await browser.MarkAsync(ANSWERED, now.ToString("O", CultureInfo.InvariantCulture));
    }

    /// <summary>Removes everything once Hasana has not answered for <see cref="READABLE_FOR" />; whether it did.</summary>
    private async Task<bool> RemoveIfTooOldAsync()
    {
        if (DateTimeOffset.TryParse(await browser.GetAsync(ANSWERED), CultureInfo.InvariantCulture, out DateTimeOffset answeredAt) && clock.GetUtcNow() - answeredAt < READABLE_FOR)
            return false;

        await ClearAsync();
        return true;
    }

    private async Task<long?> ReadOwnerAsync()
    {
        if (_isOwnerRead)
            return _owner;

        string? owner = await browser.GetAsync(IBrowserCopies.OWNER);
        if (!_isOwnerRead && long.TryParse(owner, CultureInfo.InvariantCulture, out long id))
            _owner = id;

        _isOwnerRead = true;
        return _owner;
    }
}
