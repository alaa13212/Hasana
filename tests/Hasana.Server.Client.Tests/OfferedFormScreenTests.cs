using Bunit;
using Hasana.Application.Forms;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Offering a Form on the Intake, and finding the Offered forms of a team and of every team.</summary>
public sealed class OfferedFormScreenTests : LocalisedContextBase
{
    private const long BANNER = 71;
    private const long VIDEO = 72;
    private const long TRAILER = 73;
    private const long ART = 1;
    private const long FILM = 6;

    private static readonly FormBuilderView BANNER_FORM = new(BANNER, new FormProject(DefaultServerAnswers.LAUNCH, "Launch", "Art", IsTakingAnswers: true) { TeamId = ART }, "Banner request",
        string.Empty, string.Empty, IsOpen: true, [new FormQuestionView(1, FormQuestionKind.ShortText, FormAnswerPlace.Name, "What do you need?", string.Empty, IsRequired: true)], "When?");

    private static readonly OfferedForm[] OFFERED = [new(BANNER, "Banner request", ART, "Art"), new(VIDEO, "طلب فيديو", ART, "Art"), new(TRAILER, "Trailer", FILM, "Film")];

    private readonly StubChangeFeed _changes = new();

    public OfferedFormScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IChangeFeed>(_changes);
        Server.Answer<IFormService>(service => service.SetOfferedAsync(default!, default));
        Server.Answer<IFormService>(service => service.SetOpenAsync(default!, default));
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
        Assert.Equal([$"/forms/{BANNER}", $"/forms/{VIDEO}"], page.FindAll($"#offered-by-{ART} a").Select(link => link.GetAttribute("href")));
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
        Assert.Empty(Render<MainLayout>().FindAll("#nav-request-work, #create-menu"));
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
        Assert.Empty(shell.FindAll("#nav-request-work, #create-menu"));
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
        Assert.Equal([("Banner request", $"/forms/{BANNER}"), ("طلب فيديو", $"/forms/{VIDEO}")],
            page.FindAll("#request-work-menu a").Select(link => (link.TextContent.Trim(), link.GetAttribute("href")!)));
        Assert.Equal(ART, Server.Sent<IFormService, OfferedFormsQuery>(service => service.GetOfferedFormsAsync(default!, default))[^1].TeamId);
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task The_Intake_page_shows_a_form_offered_and_taken_off_while_it_is_open()
    {
        IRenderedComponent<IntakePage> page = Render<IntakePage>(parameters => parameters.Add(intake => intake.TeamId, ART));
        Assert.Empty(page.FindAll("#request-work-button"));

        Offer(OFFERED[..1]);
        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Intake, ART)));
        page.Find("#request-work-button").Click();
        Assert.Equal("Banner request", page.Find($"#request-form-{BANNER}").TextContent.Trim());

        Offer([]);
        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Intake, ART)));
        Assert.Empty(page.FindAll("#request-work-button"));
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
        Answer(BANNER_FORM with { IsOffered = true, IsOpen = false });
        page.Find("#form-toggle").Click();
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
        IRenderedComponent<FormBuilderPage> page = ShowSettings(BANNER_FORM with { Target = FormTarget.NOBODY });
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
            new(BANNER, "Banner request", true) { IntakeTeamName = "Art", IsOffered = true }, new(VIDEO, "Video", false) { IntakeTeamName = "Art", IsOffered = true },
            new(TRAILER, "Trailer", true) { IntakeTeamName = "Art" },
        ];
        IRenderedComponent<ProjectFormsPage> page = ShowForms(canChange: true);

        Assert.Equal([offered, onceOpen], page.FindAll("[id^=form-offered-]").Select(line => Flat(line.TextContent).Trim()));
        Assert.Empty(ShowForms(canChange: false).FindAll("[id^=form-offered-]"));

        IRenderedComponent<ProjectFormsPage> ShowForms(bool canChange)
        {
            Server.Answer<IFormService, ProjectForms>(service => service.GetFormsAsync(0, default), new ProjectForms(BANNER_FORM.Project, canChange, forms));
            return Render<ProjectFormsPage>(parameters => parameters.Add(shown => shown.ProjectId, DefaultServerAnswers.LAUNCH));
        }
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

    private static string StateOf(IRenderedComponent<FormBuilderPage> page) => Flat(page.Find("#form-offer-state").TextContent).Trim();

    private void Offer(OfferedForm[] forms) => Server.Answer<IFormService, IReadOnlyList<OfferedForm>>(service => service.GetOfferedFormsAsync(default!, default), forms);

    private void Answer(FormBuilderView form) => Server.Answer<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), form);

    private IRenderedComponent<TeamPage> ShowTeam() => Render<TeamPage>(parameters => parameters.Add(page => page.TeamId, ART));

    private IRenderedComponent<FormBuilderPage> ShowSettings(FormBuilderView form)
    {
        Answer(form);
        IRenderedComponent<FormBuilderPage> page = Render<FormBuilderPage>(parameters => parameters.Add(shown => shown.ProjectId, DefaultServerAnswers.LAUNCH).Add(shown => shown.FormId, BANNER));
        page.Find("#form-settings").Click();
        return page;
    }
}
