using System.Text.Json;
using Hasana.Application.Calendar;
using Hasana.Application.DeviceCopies;
using Hasana.Application.HomePages;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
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
    IHomePageService homePages,
    IWorkingCalendarService calendars,
    IBrandingState branding,
    TimeProvider clock,
    ILogger<DeviceStore> logger) : IDeviceStore
{
    /// <summary>How many of the copies whose access cannot be checked are read again at each refresh; the others go.</summary>
    public const int MOST_READ_AGAIN = 20;

    private static readonly string NOTE_ROUTE = RemoteRoutes.RouteOf(nameof(IPrivateNoteService), nameof(IPrivateNoteService.GetNoteAsync));

    private Task _refreshing = Task.CompletedTask;

    public Task RefreshAsync() => _refreshing.IsCompleted ? _refreshing = StoreAsync() : _refreshing;

    public async Task ClearAsync()
    {
        await copies.ClearAsync();
        await unsent.ClearAsync();
    }

    private async Task StoreAsync()
    {
        DateTimeOffset since = clock.GetUtcNow();
        HashSet<StoredRead> ownNotes = [];
        MyTasks listed = new([]);
        Func<Task>[] steps =
        [
            RemoveUnreadableAsync,
            () => signIn.GetStateAsync(CancellationToken.None),
            async () => listed = await myWork.GetMyTasksAsync(new MyTasksQuery(), CancellationToken.None),
            StoreInboxAsync,
            () => projects.GetActiveProjectsAsync(CancellationToken.None),
            () => homePages.GetArrangementAsync(CancellationToken.None),
            () => calendars.GetCalendarSettingsAsync(CancellationToken.None),
            branding.ReloadAsync,
            () => StoreNotesAsync(ownNotes),
            () => RenewUncheckedAsync(since, ownNotes),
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

    private async Task RemoveUnreadableAsync()
    {
        IReadOnlyList<LiveItem> stored = await copies.ListItemsAsync();
        if (stored.Count == 0)
            return;

        CopiedItems asked = new() { TaskIds = IdsOf(stored, LiveItemKind.Task), ProjectIds = IdsOf(stored, LiveItemKind.Project) };
        CopiedItems left = await readable.GetReadableAsync(asked, CancellationToken.None);
        await copies.ForgetAboutAsync(stored.Where(item => !(item.Kind == LiveItemKind.Task ? left.TaskIds : left.ProjectIds).Contains(item.Id)).ToList());
    }

    private async Task StoreInboxAsync()
    {
        foreach (InboxQueueSummary queue in await inbox.GetQueuesAsync(CancellationToken.None))
            await inbox.GetItemsAsync(queue.Queue, CancellationToken.None);
    }

    /// <summary>Reads the notes that are not stored or were stored a while ago, and adds the read of each note there is to <paramref name="own" />.</summary>
    private async Task StoreNotesAsync(HashSet<StoredRead> own)
    {
        IReadOnlyList<PrivateNoteSummary> listed = await notes.GetNotesAsync(CancellationToken.None);
        foreach (PrivateNoteSummary note in listed)
            own.Add(StoredRead.Find(NOTE_ROUTE, [RemoteJson.ToElement(note.Id)])!);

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
        foreach (StoredRead read in (await copies.ListUncheckedAsync(since)).Where(read => !current.Contains(read)))
        {
            if (count++ >= MOST_READ_AGAIN || !await TryAsync(() => ReadAgainAsync(read)))
                await copies.ForgetAsync(read);
        }
    }

    private Task ReadAgainAsync(StoredRead read) => server.InvokeAsync<JsonElement>(read.Route, read.ReadArguments(), CancellationToken.None);

    private static List<long> IdsOf(IReadOnlyList<LiveItem> items, LiveItemKind kind) => items.Where(item => item.Kind == kind).Select(item => item.Id).ToList();
}
