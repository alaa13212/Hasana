using AngleSharp.Dom;
using Bunit;
using Hasana.Application.DeviceCopies;
using Hasana.Application.HomePages;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.RemoteService;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What the shell shows and does without a connection, once it is back, and as somebody signs out.</summary>
public sealed class OfflineShellTests : LocalisedContextBase
{
    private const string BAR = "#offline-bar";
    private const string HELD = "#offline-held";
    private const string MARK = "#unsent-mark";

    private static readonly UnsentPlace PLACE = new(UnsentKind.TaskDescription, DefaultServerAnswers.SETUP_TASK);

    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);
    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserStorage _storage = new();

    private IConnection Connection => Services.GetRequiredService<IConnection>();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    private IUnsentTexts Unsent => Services.GetRequiredService<IUnsentTexts>();

    private IReadOnlyList<long> TasksRead => Server.Sent<IDeviceCopyService, CopiedTasksQuery>(service => service.GetTasksAsync(default!, default)).SelectMany(query => query.TaskIds).ToList();

    private int StoreCount => Server.CallsTo<IHomePageService>(service => service.GetArrangementAsync(default)).Count;

    private int AskCount => Server.CallsTo<ISignInService>(service => service.GetStateAsync(default)).Count;

    public OfflineShellTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserStorage>(_storage);
    }

    [Theory]
    [InlineData("en", "No connection. You can read what this device stored, and write descriptions and private notes.", "There is no connection, so this is not possible now.")]
    [InlineData("ar", "لا يوجد اتصال. يمكنك قراءة ما حفظه هذا الجهاز، وكتابة الأوصاف والملاحظات الخاصة.", "لا يوجد اتصال، فلا يمكن فعل هذا الآن.")]
    public async Task The_shell_says_that_there_is_no_connection_and_why_things_are_off(string code, string words, string reason)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Assert.Empty(shell.FindAll(BAR));

        await LoseAsync(shell);

        Assert.Equal(words, shell.Find(BAR).TextContent.Trim());
        Assert.Equal(reason, Offline.Reason);
        await shell.InvokeAsync(Offline.Listener!.Blocked);
        shell.WaitForAssertion(() => Assert.Equal(reason, shell.Find("#shortcut-message p").TextContent));
        AssertFitsAPhone(shell);
        await shell.InvokeAsync(Connection.Answer);
        shell.WaitForAssertion(() => Assert.Empty(shell.FindAll(BAR)));
        Assert.Null(Offline.Reason);
    }

    [Fact]
    public async Task Without_a_connection_Hasana_is_asked_again_every_ten_seconds()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await LoseAsync(shell);
        int before = AskCount;

        _clock.Advance(OfflineKeeper.ASK_EVERY);
        shell.WaitForAssertion(() => Assert.Equal(before + 1, AskCount));
        _clock.Advance(OfflineKeeper.ASK_EVERY);

        shell.WaitForAssertion(() => Assert.Equal(before + 2, AskCount));
    }

    [Fact]
    public void A_page_that_needs_a_connection_is_never_started_without_one()
    {
        Server.Hold<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default));
        Connection.Lose();
        Navigation.NavigateTo("/teams");

        IRenderedComponent<OfflineGate> gate = Render<OfflineGate>(parameters => parameters.AddChildContent("<p id=\"page\">Page</p>"));

        Assert.Empty(gate.FindAll("#page"));
        Assert.Single(gate.FindAll(HELD));
    }

    [Fact]
    public async Task A_page_that_keeps_unsaved_words_stays_without_a_connection_until_the_person_gives_them_up()
    {
        Server.Refuse<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default), Refusal.NoConnection);
        Navigation.NavigateTo("/people/7");
        IRenderedComponent<OfflineGate> gate = Render<OfflineGate>(parameters => parameters.AddChildContent<LeaveUnsaved>(words => words
            .Add(shown => shown.IsUnsaved, () => true).Add(shown => shown.IsKeptAt, target => target.EndsWith("/people/8", StringComparison.Ordinal))));
        await gate.InvokeAsync(Connection.Lose);

        await gate.InvokeAsync(() => Navigation.NavigateTo("/people/8"));
        Assert.Empty(gate.FindAll(HELD));

        await gate.InvokeAsync(() => Navigation.NavigateTo("/teams"));
        Assert.EndsWith("/people/8", Navigation.Uri, StringComparison.Ordinal);
        await gate.Find("#leave-unsaved").ClickAsync();

        Assert.EndsWith("/teams", Navigation.Uri, StringComparison.Ordinal);
        gate.WaitForAssertion(() => Assert.Single(gate.FindAll(HELD)));
    }

    [Theory]
    [InlineData("en", "This page needs a connection")]
    [InlineData("ar", "هذه الصفحة تحتاج إلى اتصال")]
    public async Task A_page_that_needs_a_connection_says_so_and_offers_what_can_be_read(string code, string title)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>(parameters => parameters.Add(layout => layout.Body, "<p id=\"page\">Page</p>"));
        await LoseAsync(shell);

        await shell.InvokeAsync(() => Navigation.NavigateTo("/teams"));

        shell.WaitForAssertion(() => Assert.Equal(title, shell.Find($"{HELD} h1").TextContent));
        Assert.Empty(shell.FindAll("#page"));
        Assert.Equal(["/my-tasks", "/inbox", "/"], shell.FindAll($"{HELD} .offline-places a").Select(link => link.GetAttribute("href")).Take(3));
        AssertFitsAPhone(shell);
        await shell.InvokeAsync(() => Navigation.NavigateTo("/my-tasks"));
        shell.WaitForAssertion(() => Assert.Single(shell.FindAll("#page")));
    }

    [Fact]
    public async Task A_page_open_as_the_connection_is_lost_stays_and_one_held_opens_once_it_is_back()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>(parameters => parameters.Add(layout => layout.Body, "<p id=\"page\">Page</p>"));
        await shell.InvokeAsync(() => Navigation.NavigateTo("/teams"));
        _clock.Advance(TimeSpan.FromSeconds(1));
        await shell.InvokeAsync(Connection.Answer);

        await LoseAsync(shell);
        Assert.Single(shell.FindAll("#page"));

        await shell.InvokeAsync(() => Navigation.NavigateTo("/goals"));
        shell.WaitForAssertion(() => Assert.Empty(shell.FindAll("#page")));
        await shell.InvokeAsync(Connection.Answer);
        shell.WaitForAssertion(() => Assert.Single(shell.FindAll("#page")));
    }

    [Theory]
    [InlineData("/", true)]
    [InlineData("/my-tasks?task=12", true)]
    [InlineData("/inbox?view=Mentions", true)]
    [InlineData("/projects/7?view=board", true)]
    [InlineData("/projects/7?view=report", false)]
    [InlineData("/my-tasks?view=calendar", false)]
    [InlineData("/projects", false)]
    [InlineData("/projects/7/settings", false)]
    [InlineData("/goals", false)]
    [InlineData("/search?q=ink", false)]
    [InlineData("/reports", false)]
    public void Only_My_Tasks_Home_the_Inbox_and_projects_are_readable_without_a_connection(string address, bool isReadable) => Assert.Equal(isReadable, OfflinePages.IsReadable(address));

    [Fact]
    public async Task Once_the_connection_is_back_copies_of_what_is_out_of_reach_go()
    {
        IDeviceCopies copies = Services.GetRequiredService<IDeviceCopies>();
        await copies.BelongToAsync(DefaultServerAnswers.ADMIN.Id);
        await copies.ConfirmAsync();
        foreach (long id in new long[] { 12, 13 })
            await copies.KeepAsync(StoredRead.Find("TaskService/GetTask", [RemoteJson.ToElement(id)])!, new StoredAnswer("{}"u8.ToArray()));

        Server.Answer<IDeviceCopyService, CopiedItems, CopiedItems>(service => service.GetReadableAsync(default!, default), asked => new CopiedItems { TaskIds = asked.TaskIds.Where(id => id != 13).ToList() });

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await LetFirstStoringEndAsync(shell);
        await copies.KeepAsync(StoredRead.Find("TaskService/GetTask", [RemoteJson.ToElement(13L)])!, new StoredAnswer("{}"u8.ToArray()));
        await ReturnAsync(shell);

        await shell.WaitForAssertionAsync(async () => Assert.Equal([new LiveItem(LiveItemKind.Task, 12)], await copies.ListItemsAsync()));
        Assert.Equal(0, StoreCount);
        _clock.Advance(OfflineKeeper.RETURN_SPREAD);
        shell.WaitForAssertion(() => Assert.Equal(1, StoreCount));
    }

    [Fact]
    public async Task A_list_that_names_what_is_out_of_reach_is_read_again_as_soon_as_the_connection_is_back()
    {
        await OpenStoredAsync(new MyTasks([new MyTaskGroup(null, null, [RowOf(12)], [], [], [])]), async shell =>
        {
            Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks([]));
            Server.Answer<IDeviceCopyService, CopiedItems, CopiedItems>(service => service.GetReadableAsync(default!, default), _ => new CopiedItems());

            await ReturnAsync(shell);

            shell.WaitForAssertion(() => Assert.Single(Server.CallsTo<IMyWorkService>(service => service.GetMyTasksAsync(default!, default))));
        });
    }

    [Fact]
    public async Task A_connection_that_comes_and_goes_does_not_put_storing_off()
    {
        await OpenStoredAsync(new MyTasks([]), async shell =>
        {
            int before = AskCount;
            for (int second = 0; second < OfflineKeeper.RETURN_SPREAD.TotalSeconds; second++)
            {
                await ReturnAsync(shell);
                _clock.Advance(TimeSpan.FromSeconds(1));
            }

            shell.WaitForAssertion(() => Assert.InRange(AskCount, before + 1, before + OfflineKeeper.RETURN_SPREAD.TotalSeconds));
        });
    }

    [Fact]
    public void A_page_left_open_stores_what_is_read_most_again_every_hour()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        _clock.Advance(OfflineKeeper.STORE_AFTER);
        shell.WaitForAssertion(() => Assert.Equal(1, StoreCount));

        _clock.Advance(OfflineKeeper.STORE_EVERY);

        shell.WaitForAssertion(() => Assert.Equal(2, StoreCount));
    }

    [Fact]
    public async Task The_tasks_of_My_Tasks_are_stored_before_they_are_opened_and_again_only_after_a_while()
    {
        IDeviceCopies copies = Services.GetRequiredService<IDeviceCopies>();
        await copies.BelongToAsync(DefaultServerAnswers.ADMIN.Id);
        MyTaskGroup group = new(null, null, [RowOf(11), RowOf(13)], [RowOf(21)], [RowOf(31)], []);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks([group]));
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await LetFirstStoringEndAsync(shell);

        _clock.Advance(DeviceCopies.FRESH_FOR - OfflineKeeper.RETURN_SPREAD);
        await copies.KeepAsync(StoredRead.Find("TaskService/GetTask", [RemoteJson.ToElement(13L)])!, new StoredAnswer("{}"u8.ToArray()));

        await ReturnAsync(shell);
        _clock.Advance(OfflineKeeper.RETURN_SPREAD);
        shell.WaitForAssertion(() => Assert.Equal([11, 21], TasksRead));
        Server.ClearCalls();
        _clock.Advance(DeviceCopies.FRESH_FOR);
        await ReturnAsync(shell);
        _clock.Advance(OfflineKeeper.RETURN_SPREAD);

        shell.WaitForAssertion(() => Assert.Contains(13, TasksRead));
        Assert.DoesNotContain(31, TasksRead);
    }

    [Fact]
    public async Task A_page_opened_out_of_sight_stores_the_tasks_of_My_Tasks_once_it_is_seen()
    {
        await Services.GetRequiredService<IDeviceCopies>().BelongToAsync(DefaultServerAnswers.ADMIN.Id);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks([new MyTaskGroup(null, null, [RowOf(11)], [], [], [])]));
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(default, default), DefaultServerAnswers.BARE_TASK_DETAIL);
        Offline.IsHidden = true;
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        _clock.Advance(OfflineKeeper.STORE_AFTER);
        shell.WaitForAssertion(() => Assert.Equal(1, StoreCount));
        await shell.InvokeAsync(Services.GetRequiredService<IDeviceStore>().RefreshAsync);
        Assert.Empty(TasksRead);

        Offline.IsHidden = false;
        await shell.InvokeAsync(Offline.Listener!.Seen);

        Assert.Equal([11], TasksRead);
    }

    [Fact]
    public async Task A_stored_task_opens_without_the_people_it_could_go_to()
    {
        TaskDetail stored = DefaultServerAnswers.BARE_TASK_DETAIL with { CanAssign = true, CanReturn = true };
        ITaskService tasks = Services.GetRequiredService<ITaskService>();
        Server.Refuse<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(default, default), Refusal.NoConnection);
        Server.Refuse<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(default, default), Refusal.NoConnection);

        AssigneeCandidates candidates = await AssigneeCandidates.ReadAsync(tasks, stored with { Assignee = new PersonSummary(5, "Huda Nasser", "huda@example.com") });

        Assert.Equal("Huda Nasser", Assert.Single(candidates.People).Name);
        Assert.Empty(candidates.Destinations);
    }

    [Fact]
    public async Task Somebody_else_signed_in_meanwhile_starts_anew()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await LoseAsync(shell);
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, null, false));

        await shell.InvokeAsync(Offline.Listener!.NetworkChanged);

        Assert.EndsWith("/sign-in", Navigation.Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "A new version of Hasana is ready.", "Reload")]
    [InlineData("ar", "نسخة جديدة من Hasana جاهزة.", "إعادة التحميل")]
    public async Task An_open_page_offers_to_load_a_new_version_and_does_not_do_it_by_itself(string code, string words, string reload)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        await shell.InvokeAsync(Offline.Listener!.VersionReady);

        Assert.Equal(words, shell.Find("#version-bar span").TextContent);
        Assert.Equal(reload, shell.Find("#version-reload").TextContent.Trim());
        Assert.Empty(Services.GetRequiredService<Bunit.TestDoubles.BunitNavigationManager>().History);
        AssertFitsAPhone(shell);
    }

    [Theory]
    [InlineData("en", "1 change not sent", "Description of the task Hero")]
    [InlineData("ar", "تغيير واحد لم يُرسل", "وصف المهمة Hero")]
    public async Task A_mark_opens_the_changes_not_sent_each_with_its_reason(string code, string count, string name)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Assert.Empty(shell.FindAll(MARK));

        await shell.InvokeAsync(() => Unsent.KeepAsync(TextOf(Refusal.UnknownTask)));

        Assert.Equal(count, shell.Find(MARK).GetAttribute("title"));
        Assert.Equal(name, shell.Find(".unsent-item strong").TextContent);
        Assert.Equal(Services.GetRequiredService<IStringLocalizer<Strings>>().Name(Refusal.UnknownTask), shell.Find(".unsent-item .text-error").TextContent);
        AssertFitsAPhone(shell);
        shell.Find($"#unsent-TaskDescription-{PLACE.ItemId}-discard").Click();
        shell.WaitForAssertion(() => Assert.Empty(shell.FindAll(MARK)));
    }

    [Theory]
    [InlineData("en", "Compare texts: Description of the task Hero", "Copy: Description of the task Hero", "Discard: Description of the task Hero")]
    [InlineData("ar", "قارن النصين: وصف المهمة Hero", "نسخ: وصف المهمة Hero", "تجاهل: وصف المهمة Hero")]
    public async Task Each_change_not_sent_names_its_buttons_by_its_text(string code, string compare, string copy, string discard)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        await shell.InvokeAsync(() => Unsent.KeepAsync(TextOf(Refusal.DescriptionChangedMeanwhile)));

        IReadOnlyList<IElement> buttons = shell.FindAll(".unsent-actions button").ToList();
        Assert.Equal([compare, copy, discard], buttons.Select(button => button.GetAttribute("aria-label")!.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty)));
        Assert.All(buttons, button => Assert.Contains("Hero".Isolated(), button.GetAttribute("aria-label"), StringComparison.Ordinal));
        Assert.Equal([true, false, false], buttons.Select(button => button.HasAttribute("data-needs-connection")));
    }

    [Theory]
    [InlineData("en", "1 change was not sent yet. Signing out loses it.", "Stay signed in", "Sign out and lose them")]
    [InlineData("ar", "لم يُرسل تغيير واحد بعد. تسجيل الخروج يفقده.", "البقاء مسجّلًا", "تسجيل الخروج وفقدانها")]
    public async Task Signing_out_asks_first_while_something_is_not_sent(string code, string words, string stay, string leave)
    {
        UseLanguage(code);
        Server.Answer<ISignInService>(service => service.SignOutAsync(default));
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await shell.InvokeAsync(() => Unsent.KeepAsync(TextOf(Refusal.UnknownTask)));

        await shell.InvokeAsync(Services.GetRequiredService<ISignOut>().SignOutAsync);

        shell.WaitForAssertion(() => Assert.Contains("sign-out-question", _elements.OpenedDialogs));
        Assert.Empty(Server.CallsTo<ISignInService>(service => service.SignOutAsync(default)));
        Assert.Equal(words, shell.Find("#sign-out-question p").TextContent);
        Assert.Equal(stay, shell.Find("#sign-out-stay").TextContent);
        Assert.Equal(leave, shell.Find("#sign-out-anyway").TextContent.Trim());
        shell.Find("#sign-out-anyway").Click();
        shell.WaitForAssertion(() => Assert.EndsWith("/sign-in", Navigation.Uri, StringComparison.Ordinal));
        Assert.Empty(_storage.Values);
    }

    [Fact]
    public async Task Once_the_person_agrees_to_lose_the_texts_no_open_editor_asks_again()
    {
        Server.Answer<ISignInService>(service => service.SignOutAsync(default));
        Navigation.NavigateTo("/people/7");
        IRenderedComponent<MainLayout> shell = RenderHoldingUnsaved();
        await shell.InvokeAsync(() => Unsent.KeepAsync(TextOf(Refusal.UnknownTask)));
        await shell.InvokeAsync(Services.GetRequiredService<ISignOut>().SignOutAsync);
        Assert.True(shell.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation);

        await shell.Find("#sign-out-anyway").ClickAsync();

        Assert.EndsWith("/sign-in", Navigation.Uri, StringComparison.Ordinal);
        Assert.False(shell.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation);
        Assert.DoesNotContain("leave-unsaved-dialog", _elements.OpenedDialogs);
    }

    [Fact]
    public async Task Signing_out_with_something_unsaved_on_the_page_asks_before_the_session_ends()
    {
        Server.Answer<ISignInService>(service => service.SignOutAsync(default));
        Navigation.NavigateTo("/people/7");
        IRenderedComponent<MainLayout> shell = RenderHoldingUnsaved();

        await shell.InvokeAsync(Services.GetRequiredService<ISignOut>().SignOutAsync);

        Assert.Contains("leave-unsaved-dialog", _elements.OpenedDialogs);
        Assert.Empty(Server.CallsTo<ISignInService>(service => service.SignOutAsync(default)));
        await shell.Find("#leave-unsaved").ClickAsync();
        Assert.EndsWith("/sign-in", Navigation.Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_save_that_ends_on_this_device_as_the_person_signs_out_is_asked_about_and_kept()
    {
        Server.Answer<ISignInService>(service => service.SignOutAsync(default));
        IRenderedComponent<MainLayout> shell = Render<MainLayout>(parameters => parameters.Add(layout => layout.Body, body =>
        {
            body.OpenComponent<LeaveUnsaved>(0);
            body.AddComponentParameter(1, nameof(LeaveUnsaved.IsUnsaved), (Func<bool>)(() => false));
            body.AddComponentParameter(2, nameof(LeaveUnsaved.Settle), (Func<Task>)(() => Unsent.KeepAsync(TextOf(null))));
            body.CloseComponent();
        }));

        await shell.InvokeAsync(Services.GetRequiredService<ISignOut>().SignOutAsync);

        shell.WaitForAssertion(() => Assert.Contains("sign-out-question", _elements.OpenedDialogs));
        Assert.Empty(Server.CallsTo<ISignInService>(service => service.SignOutAsync(default)));
        Assert.Equal("Ink", Unsent.Find(PLACE)?.Text);
        Assert.NotEmpty(_storage.Values);
    }

    [Fact]
    public async Task A_sign_out_that_fails_leaves_the_page_asking_before_it_goes()
    {
        Server.Refuse<ISignInService>(service => service.SignOutAsync(default), Refusal.NoConnection);
        IRenderedComponent<MainLayout> shell = RenderHoldingUnsaved();

        await Assert.ThrowsAsync<RefusedException>(() => shell.InvokeAsync(Services.GetRequiredService<ISignOut>().LeaveAsync));

        Assert.True(shell.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation);
    }

    [Fact]
    public async Task Signing_out_before_adding_the_authenticator_code_asks_first_too()
    {
        Navigation.NavigateTo(AuthenticatorCodePage.ROUTE);
        Server.Answer<ISignInService, SignInState>(
            service => service.GetStateAsync(default),
            new SignInState(true, DefaultServerAnswers.ADMIN, false, ShouldAddAuthenticatorCode: true));
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await shell.InvokeAsync(() => Unsent.KeepAsync(TextOf(Refusal.UnknownTask)));

        shell.Find("#sign-out").Click();

        shell.WaitForAssertion(() => Assert.Contains("sign-out-question", _elements.OpenedDialogs));
        Assert.Empty(Server.CallsTo<ISignInService>(service => service.SignOutAsync(default)));
    }

    [Fact]
    public async Task Signing_out_with_everything_sent_asks_nothing_and_removes_the_copies()
    {
        Server.Answer<ISignInService>(service => service.SignOutAsync(default));
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        IDeviceCopies copies = Services.GetRequiredService<IDeviceCopies>();
        await copies.BelongToAsync(DefaultServerAnswers.ADMIN.Id);

        await shell.InvokeAsync(Services.GetRequiredService<ISignOut>().SignOutAsync);

        Assert.Empty(_elements.OpenedDialogs);
        Assert.Empty(await Services.GetRequiredService<IBrowserCopies>().ListAsync());
        Assert.EndsWith("/sign-in", Navigation.Uri, StringComparison.Ordinal);
    }

    /// <summary>The shell with a page in it that holds something unsaved.</summary>
    private IRenderedComponent<MainLayout> RenderHoldingUnsaved() => Render<MainLayout>(parameters => parameters.Add(layout => layout.Body, body =>
    {
        body.OpenComponent<LeaveUnsaved>(0);
        body.AddComponentParameter(1, nameof(LeaveUnsaved.IsUnsaved), (Func<bool>)(() => true));
        body.CloseComponent();
    }));

    private static UnsentText TextOf(Refusal? reason) =>
        new() { Place = PLACE, Name = "Hero", Text = "Ink", Over = new WrittenOver { Version = 1 }, Turn = new SaveTurn { EditorId = Guid.NewGuid(), Number = 1 }, Reason = reason };

    private static MyTaskRow RowOf(long taskId) => new(new TaskRow(taskId, "Hero", WorkStatus.ToDo, 0), null, true);

    /// <summary>Runs <paramref name="act" /> on a shell that has stored <paramref name="listed" /> and the rest, with the calls for that forgotten.</summary>
    private async Task OpenStoredAsync(MyTasks listed, Func<IRenderedComponent<MainLayout>, Task> act)
    {
        Services.AddScoped<IRemoteServiceInvoker>(provider => new CopiedReads(Server, provider.GetRequiredService<IConnection>(), provider.GetRequiredService<IDeviceCopies>(), _clock));
        await Services.GetRequiredService<IDeviceCopies>().BelongToAsync(DefaultServerAnswers.ADMIN.Id);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), listed);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await LetFirstStoringEndAsync(shell);
        await act(shell);
    }

    /// <summary>Has the shell store what is read most as after every opening, and forgets the calls for it.</summary>
    private async Task LetFirstStoringEndAsync(IRenderedComponent<MainLayout> shell)
    {
        _clock.Advance(OfflineKeeper.STORE_AFTER);
        shell.WaitForAssertion(() => Assert.Equal(1, StoreCount));
        await shell.InvokeAsync(Services.GetRequiredService<IDeviceStore>().RefreshAsync);
        Server.ClearCalls();
    }

    /// <summary>Has the connection go and come back.</summary>
    private async Task ReturnAsync(IRenderedComponent<MainLayout> shell)
    {
        await shell.InvokeAsync(Connection.Lose);
        await shell.InvokeAsync(Connection.Answer);
    }

    /// <summary>Has Hasana not answer the shell any more.</summary>
    private async Task LoseAsync(IRenderedComponent<MainLayout> shell)
    {
        Server.Refuse<ISignInService, SignInState>(service => service.GetStateAsync(default), Refusal.NoConnection);
        await shell.InvokeAsync(Connection.Lose);
        shell.WaitForElement(BAR);
    }
}
