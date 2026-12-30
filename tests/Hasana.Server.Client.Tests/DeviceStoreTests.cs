using Hasana.Application.Activity;
using Hasana.Application.DeviceCopies;
using Hasana.Application.HomePages;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.RemoteService;
using Hasana.Server.Client.Offline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What storing the things a person reads most reads, keeps and removes.</summary>
public sealed class DeviceStoreTests : LocalisedContextBase
{
    private const int MOST_READ_AGAIN = 20;
    private const int LIST_COUNT = 10;
    private const long TASK = 51;
    private const long BLOCKING_TASK = 52;
    private const long PROJECT = 53;
    private const long NOTICE_PROJECT = 54;
    private const long PAGE_PROJECT = 55;
    private const long TEAM = 56;
    private const string INTAKE = "IntakeService/GetIntake";
    private const string MY_TASKS = "MyWorkService/GetMyTasks";
    private const string INBOX = "InboxService/GetItems";
    private const string SNOOZED = "InboxService/GetSnoozed";

    /// <summary>The reads of the lists stored at each refresh.</summary>
    private static readonly string[] LISTS =
        ["InboxService/GetQueues", "ProjectService/GetActiveProjects", "HomePageService/GetArrangement", "WorkingCalendarService/GetCalendarSettings", INBOX, MY_TASKS];

    private static readonly MyTasks LISTED = new([new MyTaskGroup(null, null,
        [new MyTaskRow(new TaskRow(TASK, "Hero", WorkStatus.ToDo, 0), PROJECT, true) { WaitsOn = [new WaitedOn("Rig", BLOCKING_TASK), new WaitedOn(null)] }], [], [], [])]);

    private readonly StubBrowserCopies _browser = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    private IDeviceStore Device => Services.GetRequiredService<IDeviceStore>();

    private IDeviceCopies Copies => Services.GetRequiredService<IDeviceCopies>();

    private IReadOnlyList<string> ListsRead => Server.Routes.Where(LISTS.Contains).ToList();

    private IReadOnlyList<long> NotesRead => Server.Sent<IPrivateNoteService, long>(service => service.GetNoteAsync(default, default));

    private IReadOnlyList<long> TasksRead => Server.Sent<IDeviceCopyService, CopiedTasksQuery>(service => service.GetTasksAsync(default!, default)).SelectMany(query => query.TaskIds).ToList();

    public DeviceStoreTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserCopies>(_browser);
        DefaultServerAnswers.AnswerInbox(Server, [NoticeOf(NoticeKind.MilestoneLate) with { TaskId = TASK, ProjectId = NOTICE_PROJECT, TaskProjectId = PAGE_PROJECT, Subject = "Hero" }]);
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default), [new ProjectSummary(PROJECT, "Launch", ProjectKind.Delivery, ItemVisibility.Private, 1, "Art")]);
        Services.AddScoped<IRemoteServiceInvoker>(provider => new CopiedReads(Server, provider.GetRequiredService<IConnection>(), provider.GetRequiredService<IDeviceCopies>(), _clock));
    }

    [Fact]
    public async Task Copies_whose_access_cannot_be_checked_are_read_again_or_go()
    {
        await OpenAsync();
        StoredRead filtered = StoredRead.Find(MY_TASKS, [RemoteJson.ToElement(new MyTasksQuery { Offset = 7 })])!;
        StoredRead snoozed = StoredRead.Find(SNOOZED, [])!;
        await Copies.KeepAsync(filtered, new StoredAnswer("{}"u8.ToArray()));
        await Copies.KeepAsync(snoozed, new StoredAnswer("[]"u8.ToArray()));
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
            await Copies.KeepAsync(ReadOf(projectId), new StoredAnswer("{}"u8.ToArray()));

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

    [Fact]
    public async Task Fresh_copies_are_not_read_again_until_they_are_a_while_old()
    {
        await StoreAsync();

        await Device.RefreshAsync();

        Assert.Empty(ListsRead);
        Assert.Equal(["DeviceCopyService/GetReadable", "OrganisationBrandingService/Get", "PrivateNoteService/GetNotes", "SignInService/GetState"], Server.Routes.Distinct().Order());
        _clock.Advance(DeviceCopies.FRESH_FOR);
        await Device.RefreshAsync();
        Assert.Equal(LIST_COUNT, ListsRead.Count);
    }

    [Theory]
    [InlineData(TASK, new[] { INBOX, MY_TASKS })]
    [InlineData(BLOCKING_TASK, new[] { MY_TASKS })]
    [InlineData(PROJECT, new[] { MY_TASKS, "ProjectService/GetActiveProjects" })]
    [InlineData(NOTICE_PROJECT, new[] { INBOX })]
    [InlineData(PAGE_PROJECT, new[] { INBOX })]
    public async Task A_fresh_list_that_names_what_the_person_may_no_longer_read_is_read_again(long lost, string[] lists)
    {
        await StoreAsync();
        Server.Answer<IDeviceCopyService, CopiedItems, CopiedItems>(service => service.GetReadableAsync(default!, default),
            asked => new CopiedItems { TaskIds = asked.TaskIds.Where(id => id != lost).ToList(), ProjectIds = asked.ProjectIds.Where(id => id != lost).ToList() });

        Assert.True(await Device.CheckAsync());
        await Device.RefreshAsync();

        Assert.Equal(lists, ListsRead.Distinct().Order());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_visited_Intake_the_person_triages_is_read_again_only_once_they_no_longer_do(bool hasMembers)
    {
        await StoreAsync();
        IReadOnlyList<MemberLoad> loads = hasMembers ? [new MemberLoad(new PersonSummary(5, "Huda Nasser", "huda@example.com"), 1, 1, 0, 0)] : [];
        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default), [new IntakeGroup(TEAM, "Art", [], [], loads, 5) { IsTriagedByReader = true }]);
        await Services.GetRequiredService<IIntakeService>().GetIntakeAsync(new IntakeQuery { TeamId = TEAM }, TestContext.Current.CancellationToken);
        Server.ClearCalls();
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Device.RefreshAsync();
        Assert.DoesNotContain(INTAKE, Server.Routes);

        Server.Answer<IDeviceCopyService, CopiedItems, CopiedItems>(service => service.GetReadableAsync(default!, default), asked => new CopiedItems { TaskIds = asked.TaskIds, ProjectIds = asked.ProjectIds });
        await Device.RefreshAsync();

        Assert.Contains(INTAKE, Server.Routes);
        Assert.Empty(ListsRead);
    }

    [Fact]
    public async Task Every_list_is_read_again_when_access_cannot_be_checked()
    {
        await StoreAsync();
        Server.Fault<IDeviceCopyService, CopiedItems>(service => service.GetReadableAsync(default!, default), new RemoteServiceException("Failed", 500));

        Assert.True(await Device.CheckAsync());
        await Device.RefreshAsync();

        Assert.Equal(LIST_COUNT, ListsRead.Count);
    }

    [Fact]
    public async Task An_Inbox_that_names_a_goal_is_always_read_again()
    {
        DefaultServerAnswers.AnswerInbox(Server, [NoticeOf(NoticeKind.NamedGoalOwner) with { GoalId = 3, Subject = "Double installs" }]);
        await StoreAsync();

        await Device.RefreshAsync();

        Assert.Equal([INBOX], ListsRead);
    }

    [Fact]
    public async Task Access_to_more_than_one_call_takes_is_asked_in_pages()
    {
        MyTaskRow[] rows = Enumerable.Range(1, CopiedItems.MAX_COUNT + 1).Select(id => new MyTaskRow(new TaskRow(id, "Hero", WorkStatus.ToDo, 0), null, true)).ToArray();
        await StoreAsync(new MyTasks([new MyTaskGroup(null, null, [], [], rows, [])]));

        Assert.False(await Device.CheckAsync());

        Assert.Equal([CopiedItems.MAX_COUNT, 1], Server.Sent<IDeviceCopyService, CopiedItems>(service => service.GetReadableAsync(default!, default)).Select(asked => asked.TaskIds.Count));
    }

    [Fact]
    public async Task Copies_from_a_time_still_to_come_are_read_again()
    {
        await StoreAsync();
        StoredRead queues = StoredRead.Find(LISTS[0], [])!;
        DeviceCopies movedBack = new(_browser, new FakeTimeProvider(_clock.GetUtcNow() - TimeSpan.FromDays(1)));

        Assert.True(await Copies.IsFreshAsync(queues));
        Assert.False(await movedBack.IsFreshAsync(queues));
        Assert.NotNull(await movedBack.FindAsync(queues));
    }

    [Fact]
    public async Task A_run_the_connection_cut_short_goes_on_where_it_stopped()
    {
        await OpenAsync();
        Server.Refuse<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default), Refusal.NoConnection);
        await Device.RefreshAsync();
        Server.ClearCalls();
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default), []);
        Services.GetRequiredService<IConnection>().Answer();

        await Device.RefreshAsync();

        Assert.Equal(["HomePageService/GetArrangement", "ProjectService/GetActiveProjects", "WorkingCalendarService/GetCalendarSettings"], ListsRead.Order());
    }

    [Fact]
    public async Task A_second_tab_reads_nothing_the_first_one_just_stored()
    {
        await StoreAsync();
        DeviceCopies second = new(_browser, _clock);

        foreach (string route in LISTS.Except([INBOX, MY_TASKS]))
            Assert.True(await second.IsFreshAsync(StoredRead.Find(route, [])!));

        await Device.ClearAsync();
        Assert.False(await new DeviceCopies(_browser, _clock).IsFreshAsync(StoredRead.Find(LISTS[0], [])!));
    }

    [Fact]
    public async Task A_hidden_page_reads_its_old_lists_again_but_its_tasks_only_once_it_is_seen()
    {
        await StoreAsync();
        Offline.IsHidden = true;
        _clock.Advance(DeviceCopies.FRESH_FOR);

        await Device.RefreshAsync();
        Assert.Equal(LIST_COUNT, ListsRead.Count);
        Assert.Empty(TasksRead);

        Offline.IsHidden = false;
        await Device.FinishAsync();
        Assert.Equal([TASK], TasksRead);

        await Device.FinishAsync();
        Assert.Single(TasksRead);
    }

    [Fact]
    public async Task What_signing_out_removed_is_stored_whole_for_the_next_person()
    {
        await StoreAsync();
        await Device.ClearAsync();
        Assert.Empty(_browser.Labels);

        await StoreAsync();

        Assert.Equal(LIST_COUNT, (await Copies.ListCopiesAsync()).Count(list => LISTS.Contains(list.Read.Route)));
    }

    [Fact]
    public async Task Many_listed_tasks_are_stored_some_at_a_time_as_the_task_pane_reads_them()
    {
        MyTaskRow[] rows = Enumerable.Range(1, CopiedTasksQuery.MAX_COUNT + 1).Select(id => new MyTaskRow(new TaskRow(id, "Hero", WorkStatus.ToDo, 0), null, true)).ToArray();
        await StoreAsync(new MyTasks([new MyTaskGroup(null, null, rows, [], [], [])]));
        Services.GetRequiredService<IConnection>().Lose();

        TaskDetail stored = await Services.GetRequiredService<ITaskService>().GetTaskAsync(rows[^1].Task.Id, TestContext.Current.CancellationToken);

        Assert.Equal(rows[^1].Task.Id, stored.Id);
        foreach (string route in new[] { "CommentService/GetComments", "RecordedDecisionService/GetForTask" })
            Assert.Empty((await Copies.FindAsync(StoredRead.Find(route, [RemoteJson.ToElement(stored.Id)])!))!.ReadAnswer<object[]>()!);

        LatestTaskActivity<ActivityView> activity = (await Copies.FindAsync(StoredRead.Find("TaskActivityService/GetLatestActivity", [RemoteJson.ToElement(stored.Id)])!))!.ReadAnswer<LatestTaskActivity<ActivityView>>()!;
        Assert.Empty(activity.Each());

        Assert.All((await Copies.ListCopiesAsync()).Where(copy => copy.Read.About is { Kind: LiveItemKind.Task }), copy => Assert.NotNull(copy.Label!.Names));
    }

    [Fact]
    public async Task A_listed_task_that_went_out_of_reach_leaves_no_copy()
    {
        StoredRead task = StoredRead.Find("TaskService/GetTask", [RemoteJson.ToElement(TASK)])!;
        await StoreAsync();
        Assert.NotNull(await Copies.FindAsync(task));
        Server.Answer<IDeviceCopyService, IReadOnlyList<CopiedTask>>(service => service.GetTasksAsync(default!, default), []);
        _clock.Advance(DeviceCopies.FRESH_FOR);

        await Device.RefreshAsync();

        Assert.Null(await Copies.FindAsync(task));
    }

    /// <summary>Stores everything once, with <paramref name="listed" /> as My Tasks, and forgets the calls for it.</summary>
    private async Task StoreAsync(MyTasks? listed = null)
    {
        await OpenAsync();
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), listed ?? LISTED);
        await Device.RefreshAsync();
        Assert.Equal(LIST_COUNT, (await Copies.ListCopiesAsync()).Count(list => LISTS.Contains(list.Read.Route)));
        Server.ClearCalls();
    }

    private static InboxItemView NoticeOf(NoticeKind kind) => new(1, kind, new ActorSummary(2, "Omar Haddad", ActorKind.Person), null, null, "Notice", DefaultServerAnswers.POSTED, true);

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
