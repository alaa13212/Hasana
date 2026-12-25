using Hasana.Application.Calendar;
using Hasana.Application.DeviceCopies;
using Hasana.Application.HomePages;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Hasana.Server.Client.Branding;

namespace Hasana.Server.Client.Offline;

internal sealed class DeviceStore(
    IDeviceCopies copies,
    IUnsentTexts unsent,
    IDeviceCopyService readable,
    IMyWorkService myWork,
    IMyTaskCopies myTasks,
    IInboxService inbox,
    IPrivateNoteService notes,
    IHomePageService homePages,
    IWorkingCalendarService calendars,
    IBrandingState branding,
    ILogger<DeviceStore> logger) : IDeviceStore
{
    public async Task RefreshAsync()
    {
        try
        {
            await RemoveUnreadableAsync();
            MyTasks listed = await myWork.GetMyTasksAsync(new MyTasksQuery(), CancellationToken.None);
            foreach (InboxQueueSummary queue in await inbox.GetQueuesAsync(CancellationToken.None))
                await inbox.GetItemsAsync(queue.Queue, CancellationToken.None);

            await homePages.GetArrangementAsync(CancellationToken.None);
            await calendars.GetCalendarSettingsAsync(CancellationToken.None);
            await branding.ReloadAsync();
            foreach (PrivateNoteSummary note in await notes.GetNotesAsync(CancellationToken.None))
                await notes.GetNoteAsync(note.Id, CancellationToken.None);

            await myTasks.RefreshAsync(listed);
        }
        catch (Exception exception) when (exception is RefusedException or RemoteServiceException)
        {
            logger.LogWarning(exception, "Offline: storing what the person reads most on this device stopped early.");
        }
    }

    public async Task ClearAsync()
    {
        await copies.ClearAsync();
        await unsent.ClearAsync();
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

    private static List<long> IdsOf(IReadOnlyList<LiveItem> items, LiveItemKind kind) => items.Where(item => item.Kind == kind).Select(item => item.Id).ToList();
}
