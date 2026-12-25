using Hasana.Application.HomePages;
using Hasana.Application.Inbox;
using Hasana.Application.MyWork;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.RemoteService;
using Hasana.Server.Client.Offline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What storing the things a person reads most reads, keeps and removes.</summary>
public sealed class DeviceStoreTests : LocalisedContextBase
{
    private const int MOST_READ_AGAIN = 20;
    private const string MY_TASKS = "MyWorkService/GetMyTasks";
    private const string SNOOZED = "InboxService/GetSnoozed";

    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    private IDeviceStore Device => Services.GetRequiredService<IDeviceStore>();

    private IDeviceCopies Copies => Services.GetRequiredService<IDeviceCopies>();

    private IReadOnlyList<long> NotesRead => Server.Sent<IPrivateNoteService, long>(service => service.GetNoteAsync(default, default));

    public DeviceStoreTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddScoped<IRemoteServiceInvoker>(provider => new CopiedReads(Server, provider.GetRequiredService<IConnection>(), provider.GetRequiredService<IDeviceCopies>(), _clock));
    }

    [Fact]
    public async Task Copies_whose_access_cannot_be_checked_are_read_again_or_go()
    {
        await OpenAsync();
        StoredRead filtered = StoredRead.Find(MY_TASKS, [RemoteJson.ToElement(new MyTasksQuery { Offset = 7 })])!;
        StoredRead snoozed = StoredRead.Find(SNOOZED, [])!;
        await Copies.KeepAsync(filtered, "{}");
        await Copies.KeepAsync(snoozed, "[]");
        Server.Refuse<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), Refusal.UnknownProject);
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetSnoozedAsync(default), []);
        _clock.Advance(TimeSpan.FromMinutes(1));

        await Device.RefreshAsync();

        Assert.Null(await Copies.FindAsync(filtered));
        Assert.Equal(_clock.GetUtcNow(), (await Copies.FindAsync(snoozed))!.At);
    }

    [Fact]
    public async Task Only_the_newest_of_those_copies_are_read_again_and_the_others_go()
    {
        await OpenAsync();
        for (long projectId = 0; projectId <= MOST_READ_AGAIN; projectId++)
            await Copies.KeepAsync(ReadOf(projectId), "{}");

        _clock.Advance(TimeSpan.FromMinutes(1));

        await Device.RefreshAsync();

        Assert.Null(await Copies.FindAsync(ReadOf(0)));
        Assert.NotNull(await Copies.FindAsync(ReadOf(1)));
    }

    [Fact]
    public async Task A_note_is_read_again_only_after_a_while_and_one_that_is_gone_goes()
    {
        await OpenAsync();
        ListNotes(7, 8);
        await Device.RefreshAsync();
        Assert.Equal([7, 8], NotesRead);
        Server.ClearCalls();
        ListNotes(7);
        Server.Refuse<IPrivateNoteService, PrivateNoteDetail>(service => service.GetNoteAsync(default, default), Refusal.UnknownPrivateNote);
        _clock.Advance(TimeSpan.FromMinutes(1));

        await Device.RefreshAsync();

        Assert.Equal([8], NotesRead);
        Assert.NotNull(await Copies.FindAsync(NoteOf(7)));
        Assert.Null(await Copies.FindAsync(NoteOf(8)));
        _clock.Advance(DeviceCopies.FRESH_FOR);
        await Device.RefreshAsync();
        Assert.Equal([8, 7], NotesRead);
    }

    [Fact]
    public async Task Asking_again_while_it_runs_waits_for_the_same_run()
    {
        await OpenAsync();
        TaskCompletionSource<MyTasks> held = Server.Hold<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default));

        Task first = Device.RefreshAsync();
        Task second = Device.RefreshAsync();
        held.SetResult(new MyTasks([]));
        await Task.WhenAll(first, second);

        Assert.Single(Server.CallsTo<IHomePageService>(service => service.GetArrangementAsync(default)));
    }

    [Fact]
    public async Task One_part_that_fails_does_not_keep_the_others_from_being_stored()
    {
        await OpenAsync();
        Server.Fault<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new RemoteServiceException("Failed", 500));

        await Device.RefreshAsync();

        Assert.Single(Server.CallsTo<IHomePageService>(service => service.GetArrangementAsync(default)));
    }

    private static StoredRead ReadOf(long projectId) => StoredRead.Find(MY_TASKS, [RemoteJson.ToElement(new MyTasksQuery { Offset = (int)projectId + 1 })])!;

    private static StoredRead NoteOf(long id) => StoredRead.Find("PrivateNoteService/GetNote", [RemoteJson.ToElement(id)])!;

    private async Task OpenAsync()
    {
        await Copies.BelongToAsync(DefaultServerAnswers.ADMIN.Id);
        Server.Answer<IPrivateNoteService, long, PrivateNoteDetail>(service => service.GetNoteAsync(default, default), id => new PrivateNoteDetail(id, "Paper", 1, new SavedDescription("A4", "<p>A4</p>", 1), []));
    }

    private void ListNotes(params long[] ids) =>
        Server.Answer<IPrivateNoteService, IReadOnlyList<PrivateNoteSummary>>(service => service.GetNotesAsync(default), ids.Select(id => new PrivateNoteSummary(id, "Paper", "A4")).ToList());
}
