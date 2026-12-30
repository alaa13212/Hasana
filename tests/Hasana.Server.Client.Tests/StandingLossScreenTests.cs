using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.RemoteService;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The questions a project asks before a change of its Visibility or team takes something from people.</summary>
public sealed class StandingLossScreenTests : LocalisedContextBase
{
    private static readonly StandingLoss OMAR = new(DefaultServerAnswers.OMAR, "Designer", true);
    private static readonly StandingLoss SARA = new(DefaultServerAnswers.SARA, null, true);

    private readonly StubBrowserElements _elements = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    public StandingLossScreenTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserElements>(_elements);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(team => team.Id == DefaultServerAnswers.RIGGING ? new TeamRights(TeamRole.Lead, TeamRight.WorkOnProjects) : TeamRights.NONE));
    }

    [Theory]
    [InlineData("en", "Make this project private?", "Role: Designer, and required reviewer", "Required reviewer", "Add them as Project members")]
    [InlineData("ar", "جعل هذا المشروع خاصًا؟", "الدور: Designer، ومراجع إلزامي", "مراجع إلزامي", "إضافتهم إلى المشروع ليحتفظوا بها")]
    public void Choosing_Private_lists_who_loses_what_and_offers_ticked_to_keep_them(string code, string title, string both, string review, string offer)
    {
        UseLanguage(code);
        RefuseVisibility(OMAR, SARA);
        IRenderedComponent<ProjectSettingsPage> page = ShowSettings();

        page.Find("#project-visibility").Change("1");

        page.WaitForAssertion(() => Assert.Equal(["make-private-dialog"], _elements.OpenedDialogs));
        IElement dialog = page.Find("#make-private-dialog");
        Assert.Equal(title, dialog.QuerySelector("h2")!.TextContent);
        Assert.Equal([$"{OMAR.Person.Name}|{both}", $"{SARA.Person.Name}|{review}"],
            page.FindAll("#make-private-losses-people li").Select(row => $"{row.QuerySelector("bdi")!.TextContent}|{row.QuerySelector(".text-muted")!.TextContent.Trim()}"));
        Assert.Contains(offer, dialog.TextContent);
        Assert.True(page.Find("#make-private-losses-keep").HasAttribute("checked"));
        Assert.Equal("0", page.Find("#project-visibility").GetAttribute("value"));
        Assert.Empty(page.FindAll("[role=alert]"));
        Assert.Null(Assert.Single(SentVisibilities()).Losses);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Confirming_sends_who_was_listed_and_the_answer_to_the_offer(bool isKept)
    {
        UseLanguage("en");
        RefuseVisibility(OMAR);
        IRenderedComponent<ProjectSettingsPage> page = ShowSettings();
        page.Find("#project-visibility").Change("1");
        page.WaitForAssertion(() => Assert.Single(_elements.OpenedDialogs));
        if (!isKept)
            page.Find("#make-private-losses-keep").Change(false);

        RefuseVisibility(OMAR, SARA);
        page.Find("#make-private").Click();

        page.WaitForAssertion(() => Assert.Equal(2, _elements.OpenedDialogs.Count));
        AssertAnswer(SentVisibilities()[1].Losses, (isKept, [OMAR]));
        Assert.Equal(2, page.FindAll("#make-private-losses-people li").Count);
        Assert.Equal(isKept, page.Find("#make-private-losses-keep").HasAttribute("checked"));

        Server.Answer<IProjectService>(service => service.SetVisibilityAsync(default!, default));
        page.Find("#make-private").Click();

        page.WaitForAssertion(() => Assert.Equal(3, SentVisibilities().Count));
        AssertAnswer(SentVisibilities()[2].Losses, (isKept, [OMAR, SARA]));
        Assert.Equal(2, _elements.OpenedDialogs.Count);
    }

    [Theory]
    [InlineData("en", "Rigging will own this project. Members of الشخصيات who do not work on Rigging's projects can no longer change it.", "They can no longer read it either")]
    [InlineData("ar", "سيملك Rigging هذا المشروع. ولن يستطيع أعضاء الشخصيات الذين لا يعملون على مشاريع Rigging تغييره بعد ذلك.", "ولن يستطيعوا قراءته أيضًا")]
    public void Another_team_is_asked_about_first(string code, string intro, string privateNote)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowProject();

        page.Pick("owned-by", 1);

        Assert.Equal(["owned-by-dialog"], _elements.OpenedDialogs);
        Assert.Contains(intro, page.Find("#owned-by-dialog").TextContent);
        Assert.DoesNotContain(privateNote, page.Find("#owned-by-dialog").TextContent);
        Assert.Equal("الشخصيات", page.Find("#owned-by").TextContent.Trim());
        Assert.Empty(SentTeams());
        Assert.Empty(Server.Sent<IProjectService, long>(service => service.GetTeamChangeLossesAsync(0, 0, default)));

        AnswerPrivate();
        IRenderedComponent<ProjectPage> secret = ShowProject();
        secret.Pick("owned-by", 1);
        Assert.Contains(privateNote, secret.Find("#owned-by-dialog").TextContent);
        AssertFitsAPhone(secret);
    }

    [Fact]
    public void Picking_the_team_that_owns_the_project_asks_nothing()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowProject();

        page.Pick("owned-by", 0);

        Assert.Empty(_elements.OpenedDialogs);
    }

    [Fact]
    public void A_Private_project_s_move_lists_who_loses_what_and_asks_again_when_others_do()
    {
        UseLanguage("en");
        AnswerPrivate();
        Server.Answer<IProjectService, IReadOnlyList<StandingLoss>>(service => service.GetTeamChangeLossesAsync(0, 0, default), new[] { OMAR });
        Server.Fault<IProjectService>(service => service.SetTeamAsync(default!, default), new UnconfirmedStandingLossException([OMAR, SARA]));
        IRenderedComponent<ProjectPage> page = ShowProject();
        page.Pick("owned-by", 1);
        page.WaitForAssertion(() => Assert.Single(page.FindAll("#owned-by-losses-people li")));
        Assert.True(page.Find("#owned-by-losses-keep").HasAttribute("checked"));

        page.Find("#owned-by-confirm").Click();

        page.WaitForAssertion(() => Assert.Equal(["owned-by-dialog", "owned-by-dialog"], _elements.OpenedDialogs));
        Assert.Equal(2, page.FindAll("#owned-by-losses-people li").Count);
        Assert.Equal("الشخصيات", page.Find("#owned-by").TextContent.Trim());
        AssertAnswer(Assert.Single(SentTeams()).Losses, (true, [OMAR]));
    }

    [Fact]
    public async Task The_move_waits_for_the_check_of_who_loses_something_until_the_limit()
    {
        UseLanguage("en");
        AnswerPrivate();
        Server.Hold<IProjectService>(service => service.GetTeamChangeLossesAsync(0, 0, default));
        IRenderedComponent<ProjectPage> page = ShowProject();

        page.Pick("owned-by", 1);

        page.WaitForAssertion(() => Assert.True(page.Find("#owned-by-confirm").HasAttribute("disabled")));
        Assert.Contains("Checking who loses", page.Find("#owned-by-dialog").TextContent);

        await page.InvokeAsync(() => _clock.Advance(ProjectTeamField.CHECK_LIMIT));

        page.WaitForAssertion(() => Assert.False(page.Find("#owned-by-confirm").HasAttribute("disabled")));
        Assert.Contains("could not check who loses", page.Find("#owned-by-dialog").TextContent);
    }

    [Fact]
    public void A_check_that_fails_leaves_the_move_to_be_confirmed()
    {
        UseLanguage("en");
        AnswerPrivate();
        Server.Fault<IProjectService>(service => service.GetTeamChangeLossesAsync(0, 0, default), new RemoteServiceException("fault", 500));
        IRenderedComponent<ProjectPage> page = ShowProject();

        page.Pick("owned-by", 1);

        page.WaitForAssertion(() => Assert.Contains("could not check who loses", page.Find("#owned-by-dialog").TextContent));
        page.Find("#owned-by-confirm").Click();
        page.WaitForAssertion(() => Assert.Null(Assert.Single(SentTeams()).Losses));
    }

    [Fact]
    public void A_check_that_is_refused_says_why_and_leaves_the_move_to_be_confirmed()
    {
        UseLanguage("en");
        AnswerPrivate();
        Server.Refuse<IProjectService>(service => service.GetTeamChangeLossesAsync(0, 0, default), Refusal.TeamRetired);
        IRenderedComponent<ProjectPage> page = ShowProject();

        page.Pick("owned-by", 1);

        page.WaitForAssertion(() => Assert.Single(page.FindAll("#owned-by-dialog [role=alert]")));
        Assert.False(page.Find("#owned-by-confirm").HasAttribute("disabled"));
    }

    private static void AssertAnswer(StandingLossAnswer? answer, (bool IsKept, StandingLoss[] Listed) expected)
    {
        Assert.NotNull(answer);
        Assert.Equal(expected.IsKept, answer.ShouldAddAsMembers);
        Assert.Equal(expected.Listed.Select(loss => loss.Person.Id), answer.ListedPersonIds);
    }

    private void RefuseVisibility(params StandingLoss[] losses) =>
        Server.Fault<IProjectService>(service => service.SetVisibilityAsync(default!, default), new UnconfirmedStandingLossException(losses));

    private void AnswerPrivate() => DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Visibility = ItemVisibility.Private });

    private IReadOnlyList<ProjectVisibilityForm> SentVisibilities() => Server.Sent<IProjectService, ProjectVisibilityForm>(service => service.SetVisibilityAsync(default!, default));

    private IReadOnlyList<ProjectTeamForm> SentTeams() => Server.Sent<IProjectService, ProjectTeamForm>(service => service.SetTeamAsync(default!, default));

    private IRenderedComponent<ProjectSettingsPage> ShowSettings() => Render<ProjectSettingsPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));

    private IRenderedComponent<ProjectPage> ShowProject() => Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));
}
