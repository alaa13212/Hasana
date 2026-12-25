using System.Globalization;
using System.Text.Json;
using Hasana.Application.LiveUpdates;

namespace Hasana.Server.Client.Offline;

/// <summary><see cref="IDeviceCopies" /> in the database of the browser.</summary>
public sealed class DeviceCopies(IBrowserCopies browser, TimeProvider clock) : IDeviceCopies
{
    private const string OWNER = "owner";
    private const string ANSWERED = "answered";

    /// <summary>How long copies stay readable without a connection.</summary>
    public static readonly TimeSpan READABLE_FOR = TimeSpan.FromDays(3);
    private static readonly TimeSpan CONFIRM_EVERY = TimeSpan.FromMinutes(1);

    private long? _owner;
    private DateTimeOffset? _confirmedAt;
    private bool _isOwnerRead;
    private bool _isCleared;

    public async Task<StoredCopy?> FindAsync(StoredRead read)
    {
        if (await ReadOwnerAsync() is null || await RemoveIfTooOldAsync())
            return null;

        return await browser.GetAsync(read.Key) is { } text ? JsonSerializer.Deserialize<StoredCopy>(text) : null;
    }

    public async Task KeepAsync(StoredRead read, string json)
    {
        if (await ReadOwnerAsync() is not null)
            await browser.SetAsync(read.Key, JsonSerializer.Serialize(new StoredCopy(clock.GetUtcNow(), json)));
    }

    public Task ForgetAsync(StoredRead read) => browser.RemoveAsync([read.Key]);

    public async Task ConfirmAsync()
    {
        DateTimeOffset now = clock.GetUtcNow();
        if (now - _confirmedAt < CONFIRM_EVERY || await ReadOwnerAsync() is null)
            return;

        _confirmedAt = now;
        await browser.SetAsync(ANSWERED, now.ToString("O", CultureInfo.InvariantCulture));
    }

    public async Task BelongToAsync(long? personId)
    {
        if (await ReadOwnerAsync() != personId || personId is null)
            await ClearAsync();

        if (personId is not { } id)
            return;

        _isCleared = false;
        if (_owner == id)
            return;

        _owner = id;
        await browser.SetAsync(OWNER, id.ToString(CultureInfo.InvariantCulture));
        await ConfirmAsync();
    }

    public async Task<IReadOnlyList<LiveItem>> ListItemsAsync()
    {
        if (await ReadOwnerAsync() is null || await RemoveIfTooOldAsync())
            return [];

        return (await browser.ListAsync()).Select(StoredRead.Parse).Select(read => read?.About).OfType<LiveItem>().Distinct().ToList();
    }

    public async Task ForgetAboutAsync(IReadOnlyCollection<LiveItem> items)
    {
        if (items.Count > 0)
            await browser.RemoveAsync((await browser.ListAsync()).Where(key => StoredRead.Parse(key)?.About is { } about && items.Contains(about)).ToList());
    }

    public async Task ClearAsync()
    {
        _owner = null;
        _isOwnerRead = true;
        _isCleared = true;
        _confirmedAt = null;
        await browser.ClearAsync();
    }

    /// <summary>Removes everything once Hasana has not answered for <see cref="READABLE_FOR" />; whether it did.</summary>
    private async Task<bool> RemoveIfTooOldAsync()
    {
        string? answered = await browser.GetAsync(ANSWERED);
        if (answered is not null && clock.GetUtcNow() - DateTimeOffset.Parse(answered, CultureInfo.InvariantCulture) < READABLE_FOR)
            return false;

        await ClearAsync();
        return true;
    }

    private async Task<long?> ReadOwnerAsync()
    {
        if (_isOwnerRead)
            return _owner;

        string? owner = await browser.GetAsync(OWNER);
        if (!_isOwnerRead && !_isCleared && long.TryParse(owner, CultureInfo.InvariantCulture, out long id))
            _owner = id;

        _isOwnerRead = true;
        return _owner;
    }
}
