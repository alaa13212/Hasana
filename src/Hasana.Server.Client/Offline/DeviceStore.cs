using System.Text.Json;
using Hasana.Application.Calendar;
using Hasana.Application.DeviceCopies;
using Hasana.Application.HomePages;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Pins;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Inbox;
using Hasana.RemoteService;
using Hasana.Server.Client.Branding;

namespace Hasana.Server.Client.Offline;

internal sealed class DeviceStore(
    IDeviceCopies copies,
    IUnsentTexts unsent,
    IRemoteServiceInvoker server,
    IDeviceCopyService readable,
    ISignInService signIn,
    IMyWorkService myWork,
    IMyTaskCopies myTasks,
    IInboxService inbox,
    IPrivateNoteService notes,
    IProjectService projects,
    IPinService pins,
    IHomePageService homePages,
    IWorkingCalendarService calendars,
    IBrandingState branding,
    TimeProvider clock,
    ILogger<DeviceStore> logger) : IDeviceStore
{
    /// <summary>How many of the copies whose access cannot be checked are read again at each refresh; the others go.</summary>
    public const int MOST_READ_AGAIN = 20;

    /// <summary>How many of the projects and tasks whose copies named something out of reach are read again at each refresh.</summary>
    public const int MOST_RESTORED = 20;

    private static readonly string NOTE_ROUTE = RemoteRoutes.RouteOf(nameof(IPrivateNoteService), nameof(IPrivateNoteService.GetNoteAsync));
    private static readonly StoredRead MY_TASKS = ReadOf(RemoteRoutes.RouteOf(nameof(IMyWorkService), nameof(IMyWorkService.GetMyTasksAsync)), RemoteJson.ToElement(new MyTasksQuery()));
    private static readonly StoredRead QUEUES = ReadOf(RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetQueuesAsync)));
    private static readonly StoredRead PROJECTS = ReadOf(RemoteRoutes.RouteOf(nameof(IProjectService), nameof(IProjectService.GetActiveProjectsAsync)));
    private static readonly StoredRead PINS = ReadOf(RemoteRoutes.RouteOf(nameof(IPinService), nameof(IPinService.GetPinsAsync)));
    private static readonly StoredRead ARRANGEMENT = ReadOf(RemoteRoutes.RouteOf(nameof(IHomePageService), nameof(IHomePageService.GetArrangementAsync)));
    private static readonly StoredRead CALENDAR = ReadOf(RemoteRoutes.RouteOf(nameof(IWorkingCalendarService), nameof(IWorkingCalendarService.GetCalendarSettingsAsync)));

    /// <summary>The reads whose copies went for naming something out of reach, though the person may still read what they are about.</summary>
    private readonly HashSet<StoredRead> _dropped = [];

    private Task _refreshing = Task.CompletedTask;

    public Task RefreshAsync() => _refreshing.IsCompleted ? _refreshing = StoreAsync() : _refreshing;

    public async Task FinishAsync()
    {
        await _refreshing;
        if (myTasks.IsUnfinished)
            await RefreshAsync();
    }

    public async Task<bool> CheckAsync()
    {
        try
        {
            bool isNamed = false;
            return !await TryAsync(async () => isNamed = (await RemoveUnreadableAsync()).HasLoss) || isNamed;
        }
        catch (RefusedException)
        {
            return true;
        }
    }

    public async Task ClearAsync()
    {
        await copies.ClearAsync();
        await unsent.ClearAsync();
    }

    private async Task StoreAsync()
    {
        DateTimeOffset since = clock.GetUtcNow();
        HashSet<StoredRead> current = [];
        MyTasks listed = new([]);
        Func<Task>[] steps =
        [
            async () => current.UnionWith((await RemoveUnreadableAsync()).Current),
            () => signIn.GetStateAsync(CancellationToken.None),
            async () => listed = await ReadMyTasksAsync(current),
            () => StoreInboxAsync(current),
            () => ReadUnlessAsync(current, new AskedList(PROJECTS, () => projects.GetActiveProjectsAsync(CancellationToken.None))),
            () => ReadUnlessAsync(current, new AskedList(PINS, () => pins.GetPinsAsync(CancellationToken.None))),
            () => ReadUnlessAsync(current, new AskedList(ARRANGEMENT, () => homePages.GetArrangementAsync(CancellationToken.None))),
            () => ReadUnlessAsync(current, new AskedList(CALENDAR, () => calendars.GetCalendarSettingsAsync(CancellationToken.None))),
            branding.ReloadAsync,
            () => StoreNotesAsync(current),
            () => RenewUncheckedAsync(since, current),
            RestoreDroppedAsync,
            () => myTasks.RefreshAsync(listed),
        ];
        try
        {
            foreach (Func<Task> step in steps)
                await TryAsync(step);
        }
        catch (RefusedException refused)
        {
            logger.LogWarning(refused, "Offline: storing what the person reads most on this device stopped early.");
        }
    }

    /// <summary>Runs <paramref name="step" />; false when Hasana refuses or fails it.</summary>
    /// <exception cref="RefusedException"><see cref="Refusal.NoConnection" /></exception>
    private async Task<bool> TryAsync(Func<Task> step)
    {
        try
        {
            await step();
            return true;
        }
        catch (Exception exception) when (exception is RemoteServiceException or RefusedException { Reason: not Refusal.NoConnection })
        {
            logger.LogWarning(exception, "Offline: one part of what the person reads most could not be stored on this device.");
            return false;
        }
    }

    /// <summary>Removes the copies of projects and tasks the person may no longer read or that name one of those, and tells which stored lists may stay as they are.</summary>
    private async Task<CheckedLists> RemoveUnreadableAsync()
    {
        IReadOnlyList<LabelledRead> copied = await copies.ListCopiesAsync();
        List<LiveItem> stored = copied.Select(copy => copy.Read.About).OfType<LiveItem>().Distinct().ToList();
        List<CopiedItems> names = copied.Select(copy => copy.Label?.Names).OfType<CopiedItems>().ToList();
        CheckedIds taskIds = new(stored.Where(item => item.Kind == LiveItemKind.Task).Select(item => item.Id).Concat(names.SelectMany(items => items.TaskIds)));
        CheckedIds projectIds = new(stored.Where(item => item.Kind == LiveItemKind.Project).Select(item => item.Id).Concat(names.SelectMany(items => items.ProjectIds)));
        CheckedIds teamIds = new(names.SelectMany(items => items.TriagedTeamIds));
        for (int page = 0; page < new[] { taskIds, projectIds, teamIds }.Max(ids => ids.PageCount); page++)
        {
            CopiedItems asked = new() { TaskIds = taskIds.PageAt(page), ProjectIds = projectIds.PageAt(page), TriagedTeamIds = teamIds.PageAt(page) };
            CopiedItems left = await readable.GetReadableAsync(asked, CancellationToken.None);
            taskIds.Lost.ExceptWith(left.TaskIds);
            projectIds.Lost.ExceptWith(left.ProjectIds);
            teamIds.Lost.ExceptWith(left.TriagedTeamIds);
        }

        HashSet<LiveItem> lost = stored.Where(item => (item.Kind == LiveItemKind.Task ? taskIds : projectIds).Lost.Contains(item.Id)).ToHashSet();
        ILookup<bool, LabelledRead> byLoss = copied.Where(copy => copy.Label?.Names is not null).ToLookup(copy => copy.Label!.Names is { } items
            && (taskIds.Lost.Overlaps(items.TaskIds) || projectIds.Lost.Overlaps(items.ProjectIds) || teamIds.Lost.Overlaps(items.TriagedTeamIds)));
        HashSet<LiveItem> dropped = byLoss[true].Select(copy => copy.Read.About).OfType<LiveItem>().Where(item => !lost.Contains(item)).ToHashSet();
        _dropped.UnionWith(copied.Select(copy => copy.Read).Where(read => read.About is { } about && dropped.Contains(about)));
        await copies.ForgetAboutAsync([.. lost, .. dropped]);
        DateTimeOffset now = clock.GetUtcNow();
        return new CheckedLists(byLoss[false].Where(copy => copy.Read.About is null && copy.Label!.IsFreshAt(now)).Select(list => list.Read).ToList(),
            dropped.Count > 0 || byLoss[true].Any(copy => copy.Read.About is null));
    }

    /// <summary>Reads again what the copies removed for naming something out of reach were about, for the ones read last.</summary>
    private async Task RestoreDroppedAsync()
    {
        foreach (StoredRead read in _dropped.GroupBy(read => read.About).Take(MOST_RESTORED).SelectMany(reads => reads).ToList())
            await TryAsync(() => ReadAgainAsync(read));

        _dropped.Clear();
    }

    /// <summary>Asks for <paramref name="list" /> unless its copy is among <paramref name="current" />.</summary>
    private static Task ReadUnlessAsync(HashSet<StoredRead> current, AskedList list) => current.Contains(list.Read) ? Task.CompletedTask : list.Ask();

    /// <summary>The person's My Tasks, from the copy when it is among <paramref name="current" />.</summary>
    private async Task<MyTasks> ReadMyTasksAsync(HashSet<StoredRead> current) =>
        current.Contains(MY_TASKS) && await copies.FindAsync(MY_TASKS) is { } copy && copy.ReadAnswer<MyTasks>() is { } stored
            ? stored
            : await myWork.GetMyTasksAsync(new MyTasksQuery(), CancellationToken.None);

    private async Task StoreInboxAsync(HashSet<StoredRead> current)
    {
        await ReadUnlessAsync(current, new AskedList(QUEUES, () => inbox.GetQueuesAsync(CancellationToken.None)));
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            await ReadUnlessAsync(current, new AskedList(ReadOf(RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetItemsAsync)), RemoteJson.ToElement(queue)), () => inbox.GetItemsAsync(queue, CancellationToken.None)));
    }

    /// <summary>Reads the notes that are not stored or were stored a while ago, and adds the read of each note there is to <paramref name="current" />.</summary>
    private async Task StoreNotesAsync(HashSet<StoredRead> current)
    {
        IReadOnlyList<PrivateNoteSummary> listed = await notes.GetNotesAsync(CancellationToken.None);
        List<StoredRead> own = listed.Select(note => StoredRead.Find(NOTE_ROUTE, [RemoteJson.ToElement(note.Id)])!).ToList();
        current.UnionWith(own);
        foreach (StoredRead note in own)
        {
            if (!await copies.IsFreshAsync(note))
                await TryAsync(() => ReadAgainAsync(note));
        }
    }

    /// <summary>Reads the newest copies made before <paramref name="since" /> whose access cannot be checked again, and removes the others; those in <paramref name="current" /> stay.</summary>
    private async Task RenewUncheckedAsync(DateTimeOffset since, HashSet<StoredRead> current)
    {
        int count = 0;
        IEnumerable<LabelledRead> lists = (await copies.ListCopiesAsync()).Where(copy => copy.Read.About is null);
        DateTimeOffset now = clock.GetUtcNow();
        foreach (StoredRead read in lists.Where(list => !(list.Label is { } label && label.At >= since && label.At <= now)).Select(list => list.Read).Where(read => !current.Contains(read)))
        {
            if (count++ >= MOST_READ_AGAIN || !await TryAsync(() => ReadAgainAsync(read)))
                await copies.ForgetAsync(read);
        }
    }

    private static StoredRead ReadOf(string route, params JsonElement[] arguments) => StoredRead.Find(route, arguments)!;

    private Task ReadAgainAsync(StoredRead read) => server.InvokeAsync<JsonElement>(read.Route, read.ReadArguments(), CancellationToken.None);

    /// <summary>A list this device stores, with what asks Hasana for it.</summary>
    private sealed record AskedList(StoredRead Read, Func<Task> Ask);

    /// <summary>The ids of one kind to ask about, in pages.</summary>
    private sealed class CheckedIds(IEnumerable<long> ids)
    {
        private readonly long[][] _pages = ids.Distinct().Chunk(CopiedItems.MAX_COUNT).ToArray();

        /// <summary>Those the person may no longer read, every one until Hasana says otherwise.</summary>
        public HashSet<long> Lost => field ??= _pages.SelectMany(page => page).ToHashSet();

        public int PageCount => _pages.Length;

        /// <summary>The ids of a page; none past the last one.</summary>
        public List<long> PageAt(int index) => [.. _pages.ElementAtOrDefault(index) ?? []];
    }

    /// <summary>What checking the stored lists found.</summary>
    /// <param name="Current">The lists that name nothing the person may no longer read and were stored lately.</param>
    /// <param name="HasLoss">Whether a list, or a copy about something the person may still read, names something they may no longer read.</param>
    private sealed record CheckedLists(IReadOnlyList<StoredRead> Current, bool HasLoss);
}
