using Bunit;
using Hasana.Application.Forms;
using Hasana.Application.HomePages;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Domain.HomePages;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What the Home page of a person without work offers them to begin with, and how little room its empty Widgets take.</summary>
public sealed class HomeStartScreenTests : LocalisedContextBase
{
    private static readonly SignedInPerson MEMBER = new(7, "Omar", false, true);
    private static readonly TeamRights WORKS = new(TeamRole.Member, TeamRight.WorkOnProjects);

    private readonly StubBrowserStorage _storage = new();

    public HomeStartScreenTests()
    {
        Services.AddSingleton<IBrowserStorage>(_storage);
        AnswerRights(TeamRights.NONE);
    }

    [Theory]
    [InlineData("en", "Where to start", "Create task", "Create project")]
    [InlineData("ar", "من أين تبدأ", "إنشاء مهمة", "إنشاء مشروع")]
    public void A_team_member_without_work_is_offered_to_create_some(string code, string heading, params string[] steps)
    {
        UseLanguage(code);
        AnswerRights(WORKS);

        IRenderedComponent<Home> home = RenderSignedIn<Home>(MEMBER);

        home.WaitForAssertion(() => Assert.Equal(steps, StepNames(home)));
        Assert.Equal(heading, home.Find("#home-start h2").TextContent);
        AssertFitsAPhone(home);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Someone_in_no_team_can_look_around_and_a_workspace_admin_can_set_up_the_teams(string code)
    {
        UseLanguage(code);

        IRenderedComponent<Home> member = RenderSignedIn<Home>(MEMBER);
        IRenderedComponent<Home> admin = RenderSignedIn<Home>(DefaultServerAnswers.ADMIN);

        member.WaitForAssertion(() => Assert.Equal([TeamsPage.ROUTE, ProjectsPage.ROUTE], StepAddresses(member)));
        admin.WaitForAssertion(() => Assert.Equal([TeamsPage.ROUTE, InvitesPage.ROUTE, ProjectsPage.ROUTE], StepAddresses(admin)));
        AssertFitsAPhone(member);
        AssertFitsAPhone(admin);
    }

    [Theory]
    [InlineData("en", "You are a guest: you can read and comment, and request work from a team.", "You are in no team yet.")]
    [InlineData("ar", "أنت ضيف: يمكنك القراءة والتعليق وطلب عمل من فريق.", "لست في أي فريق بعد.")]
    public void Only_a_person_without_a_team_role_reads_that_they_are_in_no_team(string code, string guestWords, string noTeamWords)
    {
        UseLanguage(code);
        IRenderedComponent<Home> alone = RenderSignedIn<Home>(MEMBER);
        AnswerRights(new TeamRights(TeamRole.Guest, TeamRight.None));
        IRenderedComponent<Home> guest = RenderSignedIn<Home>(MEMBER);

        alone.WaitForAssertion(() => Assert.StartsWith(noTeamWords, alone.Find("#home-start > p").TextContent, StringComparison.Ordinal));
        guest.WaitForAssertion(() => Assert.Equal(guestWords, guest.Find("#home-start > p").TextContent));
        AssertFitsAPhone(guest);
    }

    [Fact]
    public async Task Requesting_work_is_offered_as_soon_as_a_team_is_known_to_offer_a_Form()
    {
        Server.Answer<IFormService, bool>(service => service.HasOfferedFormsAsync(default), true);
        IRenderedComponent<Home> home = RenderSignedIn<Home>(MEMBER);
        home.WaitForAssertion(() => Assert.Equal(2, home.FindAll(".home-start-step").Count));

        await Services.GetRequiredService<IOfferedForms>().LoadAsync();

        home.WaitForAssertion(() => Assert.Equal(RequestWorkPage.ROUTE, home.Find("#home-start-request").GetAttribute("href")));
    }

    [Fact]
    public async Task Once_dismissed_it_stays_away_for_that_person_alone()
    {
        IRenderedComponent<Home> home = RenderSignedIn<Home>(MEMBER);
        await home.WaitForElement("#home-start-dismiss").ClickAsync();

        Assert.Empty(home.FindAll("#home-start"));
        Assert.Equal([$"{HomeStart.DISMISSED_KEY}{MEMBER.Id}"], _storage.Values.Keys);
        Assert.Empty(RenderSignedIn<Home>(MEMBER).FindAll("#home-start"));
        Assert.NotNull(RenderSignedIn<Home>(MEMBER with { Id = 8 }).WaitForElement("#home-start"));
    }

    [Fact]
    public void Someone_with_work_or_without_My_numbers_does_not_see_it()
    {
        Server.Answer<IWidgetNumbersService, MyNumbers>(service => service.GetMineAsync(default), new MyNumbers(0, 0, 1, 0, 0));
        IRenderedComponent<Home> worked = RenderSignedIn<Home>(MEMBER);
        Server.Answer<IWidgetNumbersService, MyNumbers>(service => service.GetMineAsync(default), new MyNumbers(0, 0, 0, 0, 0));
        Server.Answer<IHomePageService, WidgetArrangement>(service => service.GetArrangementAsync(default), WidgetArrangement.START.Without(WidgetKind.MyNumbers));
        IRenderedComponent<Home> without = RenderSignedIn<Home>(MEMBER);

        Assert.Equal(5, worked.FindAll("#my-number .number-value").Count);
        Assert.Empty(worked.FindAll("#home-start"));
        Assert.Empty(without.FindAll("#home-start"));
    }

    [Theory]
    [InlineData("en", "Nothing to count yet.")]
    [InlineData("ar", "لا شيء للعدّ بعد.")]
    public void Every_Widget_with_nothing_to_show_is_slim_and_keeps_its_place(string code, string noNumbers)
    {
        UseLanguage(code);

        IRenderedComponent<Home> home = RenderSignedIn<Home>(MEMBER);

        Assert.Equal(["today", "my-numbers", "up-next", "waiting", "deadlines", "projects", "team-numbers", "private-notes", "drafts"], home.FindAll(".widget > .is-quiet").Select(widget => widget.Id));
        Assert.StartsWith(noNumbers, home.Find("#my-numbers-none").TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal(WidgetArrangement.START.Places.Select(place => WidgetGrid.IdOf(place.Kind)), home.FindAll(".widget").Select(widget => widget.Id));
    }

    [Fact]
    public void A_Widget_still_being_read_is_not_slim()
    {
        Server.Hold<IWidgetNumbersService>(service => service.GetMineAsync(default));

        IRenderedComponent<Home> home = RenderSignedIn<Home>(MEMBER);

        Assert.DoesNotContain("my-numbers", home.FindAll(".is-quiet").Select(widget => widget.Id));
        Assert.Empty(home.FindAll("#home-start"));
    }

    private static IEnumerable<string> StepNames(IRenderedComponent<Home> home) => home.FindAll(".home-start-name").Select(name => name.TextContent);

    private static IEnumerable<string?> StepAddresses(IRenderedComponent<Home> home) => home.FindAll(".home-start-step").Select(step => step.GetAttribute("href"));

    private void AnswerRights(TeamRights rights) =>
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => rights));
}
