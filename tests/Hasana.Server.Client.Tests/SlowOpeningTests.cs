using System.Text.Json;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Branding;
using Hasana.Application.Calendar;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;
using Hasana.RemoteService;
using Hasana.Server.Client.Branding;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What Hasana opens with on a device that stores copies, while Hasana's first answers are late or never come.</summary>
public sealed class SlowOpeningTests : LocalisedContextBase
{
    private const string TASK = "#my-task-11 .task-name";
    private const string NOTE = ".copy-note";
    private const string SECTION_NAME = "#add-my-section-name";

    private static readonly OrganisationBranding BRANDING = new() { Name = "Al-Noor" };

    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);
    private readonly StubBrowserCopies _browser = new();
    private readonly TaskCompletionSource<SignInState> _state;
    private readonly TaskCompletionSource<MyTasks> _tasks;
    private readonly TaskCompletionSource<OrganisationBranding> _branding;

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    private IBrandingState Shown => Services.GetRequiredService<IBrandingState>();

    public SlowOpeningTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserCopies>(_browser);
        Services.AddScoped<IRemoteServiceInvoker>(provider =>
            new CopiedReads(Server, provider.GetRequiredService<IConnection>(), provider.GetRequiredService<IDeviceCopies>(), _clock));
        Server.Answer<IOrganisationBrandingService, OrganisationBranding>(service => service.GetAsync(default), BRANDING);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), Mine("Rig the cape"));
        VisitBefore();
        _state = Server.Hold<ISignInService, SignInState>(service => service.GetStateAsync(default));
        _tasks = Server.Hold<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default));
        _branding = Server.Hold<IOrganisationBrandingService, OrganisationBranding>(service => service.GetAsync(default));
        Server.Hold<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
        Server.Hold<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task While_nothing_is_answered_everything_a_page_reads_waits_only_once_and_the_page_says_it_shows_a_copy(string code)
    {
        UseLanguage(code);
        Task branding = Shown.LoadAsync();
        _clock.Advance(CopiedReads.FIRST_PATIENCE);
        await branding.WaitAsync(DefaultWaitTimeout, Xunit.TestContext.Current.CancellationToken);

        IRenderedComponent<SignInGate> shell = Open();

        shell.WaitForAssertion(() => Assert.Equal("Rig the cape", shell.Find(TASK).TextContent.Trim()));
        Assert.Single(shell.FindAll(NOTE));
        Assert.Equal(BRANDING, Shown.Current);
        AssertFitsAPhone(shell);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(2L, true)]
    [InlineData(1L, false)]
    public async Task A_late_answer_that_nobody_or_somebody_else_is_signed_in_or_no_longer_an_admin_removes_the_copies_and_opens_the_page_anew(long? personId, bool isAdmin)
    {
        IRenderedComponent<SignInGate> shell = await OpenWithCopiesAsync();

        _state.SetResult(StateOf(personId is { } id ? DefaultServerAnswers.ADMIN with { Id = id, IsWorkspaceAdmin = isAdmin } : null));

        shell.WaitForAssertion(() => Assert.True(Assert.Single(Navigation.History).Options.ForceLoad));
        Assert.DoesNotContain(_browser.Answers.Keys, key => key.StartsWith("MyWorkService", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_late_answer_that_changes_the_person_signed_in_shows_without_opening_the_page_anew()
    {
        IRenderedComponent<SignInGate> shell = await OpenWithCopiesAsync();

        _state.SetResult(StateOf(DefaultServerAnswers.ADMIN with { Name = "New name" }));

        shell.WaitForAssertion(() => Assert.Equal("New name", shell.Find("#me").TextContent));
        Assert.Empty(Navigation.History);
    }

    [Fact]
    public async Task A_late_answer_replaces_the_copy_and_leaves_what_is_typed()
    {
        IRenderedComponent<SignInGate> shell = await OpenWithCopiesAsync();
        shell.Find(SECTION_NAME).Change("Later");

        _state.SetResult(StateOf(DefaultServerAnswers.ADMIN));
        _tasks.SetResult(Mine("Rig the new cape"));

        shell.WaitForAssertion(() => Assert.Equal("Rig the new cape", shell.Find(TASK).TextContent.Trim()));
        Assert.Empty(shell.FindAll(NOTE));
        Assert.Equal("Later", shell.Find(SECTION_NAME).GetAttribute("value"));
        Assert.Empty(Navigation.History);
    }

    [Fact]
    public async Task Late_branding_replaces_the_copy_in_the_page_too()
    {
        await OpenWithCopiesAsync();
        OrganisationBranding late = BRANDING with { Colour = "#b00020" };

        _branding.SetResult(late);

        await WaitUntilAsync(() => Branding.Applied.Contains(late));
        Assert.Equal(late, Shown.Current);
    }

    [Fact]
    public async Task Late_pinned_projects_replace_the_copy()
    {
        ProjectSummary pinned = DefaultServerAnswers.PROJECTS[0] with { IsPinned = true };
        TaskCompletionSource<IReadOnlyList<ProjectSummary>> held = Server.Hold<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default));
        IPinnedProjects pins = Services.GetRequiredService<IPinnedProjects>();
        await KeepAsync(ReadOf("ProjectService/GetActiveProjects"), new[] { pinned });
        Task loading = pins.LoadAsync();
        _clock.Advance(CopiedReads.FIRST_PATIENCE);
        await loading.WaitAsync(DefaultWaitTimeout, Xunit.TestContext.Current.CancellationToken);
        Assert.Equal(pinned.Name, Assert.Single(pins.Items).Name);

        held.SetResult([]);

        await WaitUntilAsync(() => pins.Items.Count == 0);
    }

    private static MyTasks Mine(string name) => new([MyTaskLists.Group(new MyTaskRow(new TaskRow(11, name, WorkStatus.ToDo, 0), null, true))]);

    private static SignInState StateOf(SignedInPerson? person) => new(true, person, true);

    private static StoredRead ReadOf(string route, params JsonElement[] arguments) => StoredRead.Find(route, arguments)!;

    private static async Task WaitUntilAsync(Func<bool> isSo)
    {
        while (!isSo())
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, Xunit.TestContext.Current.CancellationToken);
    }

    /// <summary>Stores what an earlier visit to My Tasks read.</summary>
    private void VisitBefore()
    {
        KeepAsync(ReadOf("SignInService/GetState"), StateOf(DefaultServerAnswers.ADMIN)).GetAwaiter().GetResult();
        KeepAsync(ReadOf("OrganisationBrandingService/Get"), BRANDING).GetAwaiter().GetResult();
        KeepAsync(ReadOf("MyWorkService/GetMyTasks", RemoteJson.ToElement(new MyTasksQuery())), Mine("Rig the cape")).GetAwaiter().GetResult();
        KeepAsync(ReadOf("SavedViewService/GetDefault", RemoteJson.ToElement(new SavedViewTarget { Page = SavedViewPage.MyTasks })), new PageDefault(null, true)).GetAwaiter().GetResult();
        KeepAsync(ReadOf("WorkingCalendarService/GetCalendarSettings"), new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh")).GetAwaiter().GetResult();
    }

    private async Task KeepAsync<T>(StoredRead read, T answer)
    {
        DeviceCopies copies = new(_browser, _clock);
        await copies.BelongToAsync(DefaultServerAnswers.ADMIN.Id);
        await copies.KeepAsync(read, new StoredAnswer(JsonSerializer.SerializeToUtf8Bytes(answer, RemoteJson.OPTIONS)));
    }

    private async Task<IRenderedComponent<SignInGate>> OpenWithCopiesAsync()
    {
        UseLanguage("en");
        Task branding = Shown.LoadAsync();
        _clock.Advance(CopiedReads.FIRST_PATIENCE);
        await branding.WaitAsync(DefaultWaitTimeout, Xunit.TestContext.Current.CancellationToken);
        IRenderedComponent<SignInGate> shell = Open();
        shell.WaitForAssertion(() => Assert.Single(shell.FindAll(NOTE)));
        return shell;
    }

    /// <summary>Opens My Tasks as the shell does, with the name of the person signed in beside it.</summary>
    private IRenderedComponent<SignInGate> Open() => Render<SignInGate>(parameters => parameters
        .Add(gate => gate.Route, Home.ROUTE)
        .Add(gate => gate.ChildContent, state => builder =>
        {
            builder.OpenElement(0, "p");
            builder.AddAttribute(1, "id", "me");
            builder.AddContent(2, state.Person!.Name);
            builder.CloseElement();
            builder.OpenComponent<CascadingValue<SignedInPerson>>(3);
            builder.AddAttribute(4, "Value", state.Person);
            builder.AddAttribute(5, "IsFixed", true);
            builder.AddAttribute(6, "ChildContent", (RenderFragment)(page =>
            {
                page.OpenComponent<MyTasksPage>(0);
                page.CloseComponent();
            }));
            builder.CloseComponent();
        }));
}
