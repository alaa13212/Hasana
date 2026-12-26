using Bunit;
using Hasana.Application.Forms;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Offering a Form on the Intake, and finding the Offered forms of a team and of every team.</summary>
public sealed class OfferedFormScreenTests : LocalisedContextBase
{
    private const long BANNER = 71;
    private const long VIDEO = 72;
    private const long TRAILER = 73;
    private const long ART = 1;
    private const long FILM = 6;

    private static readonly Guid BANNER_KEY = Guid.NewGuid();
    private static readonly Guid VIDEO_KEY = Guid.NewGuid();

    private static readonly FormBuilderView BANNER_FORM = new(BANNER, new FormProject(DefaultServerAnswers.LAUNCH, "Launch", "Art", IsTakingAnswers: true) { TeamId = ART }, "Banner request",
        string.Empty, string.Empty, FormAudience.Organisation, [new FormQuestionView(1, FormQuestionKind.ShortText, FormAnswerPlace.Name, "What do you need?", string.Empty, IsRequired: true)], "When?")
    { CanBeOffered = true };

    private static readonly OfferedForm[] OFFERED =
    [
        new(BANNER, "Banner request", ART, "Art") { LinkKey = BANNER_KEY }, new(VIDEO, "طلب فيديو", ART, "Art") { LinkKey = VIDEO_KEY }, new(TRAILER, "Trailer", FILM, "Film") { LinkKey = Guid.NewGuid() },
    ];

    private readonly StubChangeFeed _changes = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    public OfferedFormScreenTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IChangeFeed>(_changes);
        Server.Answer<IFormService>(service => service.SetOfferedAsync(default!, default));
        Server.Answer<IFormService>(service => service.SetAudienceAsync(default!, default));
    }

    [Theory]
    [InlineData("en", "Request work", "Find a form or team", "Nothing matches “poster”.")]
    [InlineData("ar", "طلب عمل", "ابحث عن نموذج أو فريق", "لا شيء يطابق «poster».")]
    public void Request_work_lists_every_teams_forms_under_the_team_and_finds_them_by_form_or_team(string code, string heading, string find, string nothing)
    {
        UseLanguage(code);
        Offer(OFFERED);
        IRenderedComponent<RequestWorkPage> page = Render<RequestWorkPage>();

        Assert.Equal(heading, page.Find("h1").TextContent.Trim());
        Assert.Equal(find, page.Find("#find-offered-form").GetAttribute("aria-label"));
        Assert.Equal(["Art", "Film"], page.FindAll("h2").Select(team => team.TextContent));
        Assert.Equal([$"/forms/{BANNER_KEY}", $"/forms/{VIDEO_KEY}"], page.FindAll($"#offered-by-{ART} li a").Select(link => link.GetAttribute("href")));
        Assert.Equal(["/teams/1", "/teams/6"], page.FindAll("h2 a").Select(link => link.GetAttribute("href")));
        AssertFitsAPhone(page);

        Assert.Equal([VIDEO], FindBy("فيديو"));
        Assert.Equal([TRAILER], FindBy(" film "));
        Assert.Empty(FindBy("poster"));
        Assert.Equal(nothing, Flat(page.Find("#offered-form-search-status").TextContent).Trim());
        Assert.Equal([BANNER, VIDEO, TRAILER], FindBy(" "));

        IEnumerable<long> FindBy(string words)
        {
            page.Find("#find-offered-form").Input(words);
            return page.FindAll("[id^=offered-form-]:is(a)").Select(link => long.Parse(link.Id!.Split('-')[^1])).ToList();
        }
    }

    [Fact]
    public void Enter_opens_the_first_form_found_and_a_form_says_what_it_is_for()
    {
        Offer([OFFERED[0] with { Introduction = "Ask for artwork" }, .. OFFERED[1..]]);
        IRenderedComponent<RequestWorkPage> page = Render<RequestWorkPage>();
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        string address = navigation.Uri;
        Assert.Equal(["Ask for artwork"], page.FindAll(".offered-form-about").Select(about => about.TextContent));

        page.Find("#find-offered-form").KeyDown("Enter");
        Assert.Equal(address, navigation.Uri);
        page.Find("#find-offered-form").Input("فيديو");
        page.Find("#find-offered-form").KeyDown("Enter");

        Assert.EndsWith($"/forms/{VIDEO_KEY}", navigation.Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "No team offers an open form.")]
    [InlineData("ar", "لا يعرض أي فريق نموذجًا مفتوحًا.")]
    public void Request_work_says_when_no_team_offers_a_form(string code, string none)
    {
        UseLanguage(code);

        IRenderedComponent<RequestWorkPage> page = Render<RequestWorkPage>();

        Assert.Equal(none, page.Find("#no-offered-forms").TextContent.Trim());
        Assert.Empty(page.FindAll("#find-offered-form"));
    }

    [Theory]
    [InlineData("en", "Request work", "Create")]
    [InlineData("ar", "طلب عمل", "إنشاء")]
    public void The_sidebar_and_the_Create_menu_lead_to_Request_work_while_a_team_offers_a_form(string code, string words, string create)
    {
        UseLanguage(code);
        Assert.Empty(Render<MainLayout>().FindAll("#nav-request-work"));
        Server.Answer<IFormService, bool>(service => service.HasOfferedFormsAsync(default), true);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal((words, "request-work"), (shell.Find("#nav-request-work").TextContent.Trim(), shell.Find("#nav-request-work").GetAttribute("href")));
        Assert.Equal(create, shell.Find("#create-menu").GetAttribute("aria-label"));
        shell.Find("#create-menu").Click();
        Assert.Equal((words, "/request-work"), (shell.Find("#create-request-work").TextContent.Trim(), shell.Find("#create-request-work").GetAttribute("href")));
        shell.Find("#create-request-work").Click();
        Assert.Empty(shell.FindAll("#create-menu-content"));
        AssertFitsAPhone(shell);
    }

    [Fact]
    public void The_shell_stands_without_Request_work_when_reading_the_offered_forms_fails()
    {
        Server.Refuse<IFormService, bool>(service => service.HasOfferedFormsAsync(default), Refusal.UnknownForm);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.NotEmpty(shell.FindAll("#account-menu"));
        Assert.Empty(shell.FindAll("#nav-request-work"));
        shell.Find("#create-menu").Click();
        Assert.Empty(shell.FindAll("#create-request-work"));
    }

    [Theory]
    [InlineData("en", "Request work")]
    [InlineData("ar", "طلب عمل")]
    public void A_teams_page_lists_its_offered_forms_under_Request_work(string code, string words)
    {
        UseLanguage(code);
        Assert.Empty(ShowTeam().FindAll("#request-work-button"));
        Offer(OFFERED[..2]);

        IRenderedComponent<TeamPage> page = ShowTeam();

        Assert.Equal(words, page.Find("#request-work-button").TextContent.Trim());
        page.Find("#request-work-button").Click();
        Assert.Equal([("Banner request", $"/forms/{BANNER_KEY}"), ("طلب فيديو", $"/forms/{VIDEO_KEY}")],
            page.FindAll("#request-work-menu a").Select(link => (link.TextContent.Trim(), link.GetAttribute("href")!)));
        Assert.Equal(ART, Server.Sent<IFormService, OfferedFormsQuery>(service => service.GetOfferedFormsAsync(default!, default))[^1].TeamId);
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task The_Intake_page_shows_a_form_offered_and_taken_off_while_it_is_open()
    {
        IRenderedComponent<IntakePage> page = ShowIntake();
        Assert.Empty(page.FindAll("#request-work-button"));

        Offer(OFFERED[..1]);
        await RaiseIntakeChangedAsync(page);
        page.Find("#request-work-button").Click();
        Assert.Equal("Banner request", page.Find($"#request-form-{BANNER}").TextContent.Trim());

        Offer([]);
        await RaiseIntakeChangedAsync(page);
        Assert.Empty(page.FindAll("#request-work-button"));
    }

    [Fact]
    public void The_team_and_Intake_pages_stand_without_the_menu_when_reading_the_offered_forms_fails()
    {
        Server.Fault<IFormService, IReadOnlyList<OfferedForm>>(service => service.GetOfferedFormsAsync(default!, default), new HttpRequestException("offline"));

        AssertStandsWithoutMenu(ShowTeam());
        AssertStandsWithoutMenu(ShowIntake());
    }

    [Fact]
    public async Task The_team_and_Intake_pages_do_not_wait_for_offered_forms_that_never_come()
    {
        Server.Hold<IFormService, IReadOnlyList<OfferedForm>>(service => service.GetOfferedFormsAsync(default!, default));
        IRenderedComponent<TeamPage> team = ShowTeam();
        IRenderedComponent<IntakePage> intake = ShowIntake();
        AssertStandsWithoutMenu(team);
        AssertStandsWithoutMenu(intake);

        await intake.InvokeAsync(() => _clock.Advance(RequestWorkMenu.READ_LIMIT));
        AssertStandsWithoutMenu(intake);

        Offer(OFFERED[..1]);
        await RaiseIntakeChangedAsync(intake);
        Assert.NotEmpty(intake.FindAll("#request-work-button"));

        Server.Hold<IFormService, IReadOnlyList<OfferedForm>>(service => service.GetOfferedFormsAsync(default!, default));
        await RaiseIntakeChangedAsync(intake);
        await intake.InvokeAsync(() => _clock.Advance(RequestWorkMenu.READ_LIMIT));
        intake.WaitForAssertion(() => AssertStandsWithoutMenu(intake));
    }

    [Fact]
    public async Task Reading_whether_any_team_offers_a_form_gives_up_and_keeps_what_was_read_before()
    {
        IOfferedForms offered = Services.GetRequiredService<IOfferedForms>();
        Server.Answer<IFormService, bool>(service => service.HasOfferedFormsAsync(default), true);
        await offered.LoadAsync();

        Server.Hold<IFormService, bool>(service => service.HasOfferedFormsAsync(default));
        Task read = offered.LoadAsync();
        Assert.False(read.IsCompleted);
        _clock.Advance(IOfferedForms.READ_LIMIT);

        await read.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);
        Assert.True(offered.HasAny);
    }

    [Fact]
    public async Task Request_work_lists_the_forms_without_waiting_for_the_navigation()
    {
        TaskCompletionSource<IReadOnlyList<OfferedForm>> read = Server.Hold<IFormService, IReadOnlyList<OfferedForm>>(service => service.GetOfferedFormsAsync(default!, default));
        Server.Hold<IFormService, bool>(service => service.HasOfferedFormsAsync(default));
        IRenderedComponent<RequestWorkPage> page = Render<RequestWorkPage>();

        await page.InvokeAsync(() => read.SetResult(OFFERED));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll($"#offered-form-{BANNER}")));
    }

    [Fact]
    public void Buttons_that_change_a_form_do_not_wait_for_the_navigation()
    {
        Server.Hold<IFormService, bool>(service => service.HasOfferedFormsAsync(default));
        IRenderedComponent<FormBuilderPage> settings = ShowSettings(BANNER_FORM);
        settings.Find("#form-offer").Click();
        settings.Find("#form-audience-Nobody").Change("on");

        Assert.False(settings.Find("#form-offer").HasAttribute("disabled"));
        Assert.False(settings.Find("#form-audience-Nobody").HasAttribute("disabled"));

        IRenderedComponent<ProjectFormsPage> list = ShowForms(new ProjectForms(BANNER_FORM.Project, true, [new FormSummary(BANNER, "Banner request", FormAudience.Organisation)]));
        list.Find($"#form-actions-{BANNER}-button").Click();
        list.Find($"#form-toggle-{BANNER}").Click();
        list.Find($"#form-actions-{BANNER}-button").Click();
        Assert.False(list.Find($"#form-toggle-{BANNER}").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData("en", "Offered, but not on Art's Intake while the project is completed or archived")]
    [InlineData("ar", "معروض، لكنه لا يظهر ضمن طلبات فريق Art ما دام المشروع مكتملًا أو مؤرشفًا")]
    public void An_offered_form_of_a_finished_project_is_not_said_to_be_on_the_Intake(string code, string waits)
    {
        UseLanguage(code);
        FormProject finished = BANNER_FORM.Project with { IsTakingAnswers = false };

        Assert.Equal(waits, StateOf(ShowSettings(BANNER_FORM with { Project = finished, IsOffered = true })));
        IRenderedComponent<ProjectFormsPage> list = ShowForms(new ProjectForms(finished, true, [new FormSummary(BANNER, "Banner request", FormAudience.Organisation) { IntakeTeamName = "Art", IsOffered = true }]));
        Assert.Equal(waits, Flat(list.Find($"#form-offered-{BANNER}").TextContent).Trim());
    }

    [Theory]
    [InlineData("en", "Not offered on Art's Intake", "Offer on the Intake", "Offered on Art's Intake", "Stop offering", "Offered on Art's Intake once it opens")]
    [InlineData("ar", "غير معروض ضمن طلبات فريق Art", "عرض ضمن طلبات الفريق", "معروض ضمن طلبات فريق Art", "إيقاف العرض", "يُعرض ضمن طلبات فريق Art عند فتحه")]
    public void A_form_is_offered_and_taken_off_in_its_settings(string code, string not, string offer, string offered, string stop, string onceOpen)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowSettings(BANNER_FORM);
        Assert.Equal((not, offer), (StateOf(page), page.Find("#form-offer").TextContent.Trim()));

        Answer(BANNER_FORM with { IsOffered = true });
        page.Find("#form-offer").Click();

        Assert.Equal((offered, stop), (StateOf(page), page.Find("#form-offer").TextContent.Trim()));
        Answer(BANNER_FORM with { IsOffered = true, Audience = FormAudience.Nobody });
        page.Find("#form-audience-Nobody").Change("on");
        Assert.Equal(onceOpen, StateOf(page));
        page.Find("#form-offer").Click();
        Assert.Equal([(BANNER, true), (BANNER, false)],
            Server.Sent<IFormService, FormOfferForm>(service => service.SetOfferedAsync(default!, default)).Select(form => (form.FormId, form.IsOffered)));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Art can offer only a form that sends to its own Intake.", "Once saved, it sends elsewhere and Art no longer offers it.")]
    [InlineData("ar", "لا يعرض فريق Art إلا نموذجًا يُرسل إلى طلباته.", "بعد الحفظ يُرسل إلى مكان آخر ولا يعود فريق Art يعرضه.")]
    public async Task Only_a_form_that_sends_to_its_own_Intake_can_be_offered(string code, string cannot, string ends)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowSettings(BANNER_FORM with { Target = FormTarget.NOBODY, CanBeOffered = false });
        Assert.Equal(cannot, StateOf(page));
        Assert.Empty(page.FindAll("#form-offer"));

        Answer(BANNER_FORM with { IsOffered = true });
        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));
        page.Find("#form-target").Click();
        page.Find("#form-target-option-1").Click();

        Assert.Equal(ends, StateOf(page));
    }

    [Theory]
    [InlineData("en", "Offered on Art's Intake", "Offered on Art's Intake once it opens")]
    [InlineData("ar", "معروض ضمن طلبات فريق Art", "يُعرض ضمن طلبات فريق Art عند فتحه")]
    public void The_projects_forms_say_which_are_offered_to_whoever_changes_them(string code, string offered, string onceOpen)
    {
        UseLanguage(code);
        FormSummary[] forms =
        [
            new(BANNER, "Banner request", FormAudience.Organisation) { IntakeTeamName = "Art", IsOffered = true }, new(VIDEO, "Video", FormAudience.Nobody) { IntakeTeamName = "Art", IsOffered = true },
            new(TRAILER, "Trailer", FormAudience.Organisation) { IntakeTeamName = "Art" },
        ];
        IRenderedComponent<ProjectFormsPage> page = ShowForms(new ProjectForms(BANNER_FORM.Project, true, forms));

        Assert.Equal([offered, onceOpen], page.FindAll("[id^=form-offered-]").Select(line => Flat(line.TextContent).Trim()));
        Assert.Empty(ShowForms(new ProjectForms(BANNER_FORM.Project, false, forms)).FindAll("[id^=form-offered-]"));
    }

    [Theory]
    [InlineData("en", "offered the form “Banner” on the team's Intake", "took the form “Banner” off the team's Intake")]
    [InlineData("ar", "عرض النموذج «Banner» ضمن طلبات الفريق", "أزال النموذج «Banner» من طلبات الفريق")]
    public void Project_activity_tells_of_a_form_offered_and_taken_off(string code, string offered, string takenOff)
    {
        UseLanguage(code);
        ProjectActivityView[] latest = new[] { ProjectActivityKind.FormOffered, ProjectActivityKind.FormTakenOffIntake }
            .Select(kind => new ProjectActivityView(DefaultServerAnswers.MONA.AsActor(), DefaultServerAnswers.POSTED, kind, null, null) { ToLabelOrName = "Banner" }).ToArray();

        IRenderedComponent<ProjectActivityList> list = Render<ProjectActivityList>(parameters => parameters.Add(shown => shown.ProjectId, 1).Add(shown => shown.Latest, latest));

        IReadOnlyList<string> lines = list.FindAll(".activity-text").Select(line => Flat(line.TextContent)).ToList();
        Assert.EndsWith(offered, lines[0]);
        Assert.EndsWith(takenOff, lines[1]);
    }

    private static void AssertStandsWithoutMenu<TPage>(IRenderedComponent<TPage> page) where TPage : IComponent
    {
        Assert.NotEmpty(page.FindAll("#team-views"));
        Assert.Empty(page.FindAll("#request-work-button"));
    }

    private static string StateOf(IRenderedComponent<FormBuilderPage> page) => Flat(page.Find("#form-offer-state").TextContent).Trim();

    private void Offer(OfferedForm[] forms) => Server.Answer<IFormService, IReadOnlyList<OfferedForm>>(service => service.GetOfferedFormsAsync(default!, default), forms);

    private void Answer(FormBuilderView form) => Server.Answer<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), form);

    private IRenderedComponent<TeamPage> ShowTeam() => Render<TeamPage>(parameters => parameters.Add(page => page.TeamId, ART));

    private IRenderedComponent<IntakePage> ShowIntake() => Render<IntakePage>(parameters => parameters.Add(page => page.TeamId, ART));

    private Task RaiseIntakeChangedAsync(IRenderedComponent<IntakePage> page)
    {
        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default), [.. DefaultServerAnswers.INTAKE_GROUPS]);
        return page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Intake, ART)));
    }

    private IRenderedComponent<ProjectFormsPage> ShowForms(ProjectForms forms)
    {
        Server.Answer<IFormService, ProjectForms>(service => service.GetFormsAsync(0, default), forms);
        return Render<ProjectFormsPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));
    }

    private IRenderedComponent<FormBuilderPage> ShowSettings(FormBuilderView form)
    {
        Answer(form);
        IRenderedComponent<FormBuilderPage> page = Render<FormBuilderPage>(parameters => parameters.Add(shown => shown.ProjectId, DefaultServerAnswers.LAUNCH).Add(shown => shown.FormId, BANNER));
        page.Find("#form-settings").Click();
        return page;
    }
}
