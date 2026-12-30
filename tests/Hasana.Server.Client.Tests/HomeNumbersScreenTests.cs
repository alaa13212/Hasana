using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.HomePages;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Teams;
using Hasana.Domain.HomePages;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What the My numbers and Team numbers Widgets of the Home page show, where they lead, and how a person picks the teams.</summary>
public sealed class HomeNumbersScreenTests : LocalisedContextBase
{
    private const string TEAMS = "widget-teamnumbers-teams";

    private static readonly TeamRights MEMBER = new(TeamRole.Member, TeamRight.WorkOnProjects);
    private static readonly TeamNumbers ART = new(DefaultServerAnswers.ART, "Art", 14, 3, 9, 2, 0, 4);
    private static readonly TeamNumbers ENGINEERING = new(DefaultServerAnswers.ENGINEERING, "Engineering", 5, 0, 1, 0, 1, 2);

    private readonly StubBrowserElements _elements = new();
    private WidgetArrangement _stored = new([new WidgetPlace(WidgetKind.MyNumbers), new WidgetPlace(WidgetKind.TeamNumbers)], true);

    public HomeNumbersScreenTests()
    {
        Services.AddSingleton<IBrowserElements>(_elements);
        Server.Answer<IHomePageService, WidgetArrangement>(service => service.GetArrangementAsync(default), () => _stored);
        Server.Answer<IHomePageService, WidgetTeamsForm>(service => service.TickTeamsAsync(default!, default), form => _stored = _stored.WithTeamsTicked(form.Kind, form.TeamIds));
        Server.Answer<IHomePageService, WidgetTeamForm>(service => service.UntickTeamAsync(default!, default), form => _stored = _stored.WithTeamUnticked(form.Kind, form.TeamId));
        Server.Answer<IHomePageService, WidgetForm>(service => service.FollowOwnTeamsAsync(default!, default), form => _stored = _stored.FollowingOwnTeams(form.Kind));
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(team => team.Id == DefaultServerAnswers.ENGINEERING ? MEMBER : TeamRights.NONE));
        Server.Answer<IWidgetNumbersService, WidgetTeamsQuery, IReadOnlyList<TeamNumbers>>(service => service.GetTeamsAsync(default!, default),
            query => new[] { ART, ENGINEERING }.Where(team => (query.TeamIds ?? [DefaultServerAnswers.ENGINEERING]).Contains(team.TeamId)).ToList());
    }

    [Theory]
    [InlineData("en", "My numbers", "Open tasks", "Late", "Completed in 30 days", "Reviews and decisions owed", "Waiting on others")]
    [InlineData("ar", "أرقامي", "المهام المفتوحة", "المتأخرة", "المكتملة خلال 30 يومًا", "مراجعات وقرارات مستحقة عليك", "بانتظار الآخرين")]
    public void My_numbers_are_tiles_that_lead_to_what_they_count_under_a_heading_that_leads_to_My_report(string code, string heading, params string[] names)
    {
        UseLanguage(code);
        Server.Answer<IWidgetNumbersService, MyNumbers>(service => service.GetMineAsync(default), new MyNumbers(1204, 2, 0, 1, 0));

        IRenderedComponent<Home> home = Render<Home>();

        IElement link = home.Find("#my-numbers h2 a");
        Assert.Equal((heading, MyReportPage.ROUTE), (link.TextContent.Trim(), link.GetAttribute("href")));
        Assert.Equal(names, home.FindAll("#my-number .number-name").Select(name => name.TextContent));
        Assert.Equal(["1,204", "2", "0", "1", "0"], home.FindAll("#my-number .number-value").Select(value => value.TextContent.Replace('\u066C', ',')));
        Assert.Equal(MyTasksPage.ROUTE, home.Find("#my-number-open").GetAttribute("href"));
        Assert.Equal([FilterField.Assignee, FilterField.Late], FieldsOf(home.Find("#my-number-late")));
        Assert.Equal([FilterField.Assignee, FilterField.CompletedOn], FieldsOf(home.Find("#my-number-completed")));
        Assert.Equal([FilterField.WhoMustAct, FilterField.Assignee], FieldsOf(home.Find("#my-number-owed")));
        Assert.Equal([FilterField.Assignee, FilterField.WhoMustAct, FilterField.CompletedOn], FieldsOf(home.Find("#my-number-waiting")));
        Assert.Equal(["my-number-late"], home.FindAll("#my-number .is-late").Select(tile => tile.Id));
        Assert.Equal(["my-number-completed", "my-number-waiting"], home.FindAll("#my-number .is-none").Select(tile => tile.Id));
        AssertFitsAPhone(home);
    }

    [Theory]
    [InlineData("en", "Nothing to count yet.")]
    [InlineData("ar", "لا شيء للعدّ بعد.")]
    public void A_team_with_nothing_to_count_says_so_in_place_of_a_row_of_zeros(string code, string words)
    {
        UseLanguage(code);
        Server.Answer<IWidgetNumbersService, IReadOnlyList<TeamNumbers>>(service => service.GetTeamsAsync(default!, default), [new TeamNumbers(DefaultServerAnswers.ART, "Art", 0, 0, 0, 0, 0, 0)]);

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(words, home.Find("#team-numbers-none").TextContent.Trim());
        Assert.Empty(home.FindAll("#team-number"));
    }

    [Fact]
    public void A_retired_team_is_not_offered_to_the_Widget()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.Retiring(DefaultServerAnswers.TeamListWithRights(_ => MEMBER), DefaultServerAnswers.ART));
        IRenderedComponent<Home> home = Render<Home>();

        home.Find($"#{TEAMS}").Click();

        Assert.DoesNotContain("Art", home.FindAll($"#{TEAMS}-menu label.picker-option").Select(team => team.TextContent.Trim()));
        Assert.NotNull(home.Find($"#{TEAMS}-team-{DefaultServerAnswers.RIGGING}"));
    }

    [Theory]
    [InlineData("en", "All my teams", "Waiting in Intake", "In review or awaiting a decision", "Active projects")]
    [InlineData("ar", "كل فرقي", "بانتظار الفرز في طلبات الفريق", "قيد المراجعة أو بانتظار قرار", "المشاريع النشطة")]
    public void One_team_is_shown_as_tiles_with_its_zeros_and_no_red_without_late_work(string code, string choice, params string[] names)
    {
        UseLanguage(code);

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(choice, home.Find($"#{TEAMS}").TextContent.Trim());
        Assert.Equal(["5", "0", "1", "0", "1", "2"], home.FindAll("#team-number .number-value").Select(value => value.TextContent));
        Assert.Equal(names, home.FindAll("#team-number .number-name").Skip(3).Select(name => name.TextContent));
        Assert.Empty(home.FindAll("#team-number .is-late"));
        Assert.Equal([FilterField.AssigneeTeam, FilterField.CompletedOn], FieldsOf(home.Find("#team-number-open")));
        Assert.Equal([FilterField.Intake], FieldsOf(home.Find("#team-number-intake")));
        Assert.Equal([FilterField.AssigneeTeam, FilterField.Status], FieldsOf(home.Find("#team-number-review")));
        Assert.Equal(FilterOf.Projects, QueryOf(home.Find("#team-number-projects")).Where!.Of);
        AssertFitsAPhone(home);
    }

    [Theory]
    [InlineData("en", "2 teams", "\u2068Art\u2069, \u2068Late\u2069: 3")]
    [InlineData("ar", "فريقان", "\u2068Art\u2069، \u2068المتأخرة\u2069: 3")]
    public void Several_teams_have_a_line_each_and_no_total(string code, string choice, string late)
    {
        UseLanguage(code);
        _stored = _stored.WithTeamsTicked(WidgetKind.TeamNumbers, [ART.TeamId, ENGINEERING.TeamId]);

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(choice, home.Find($"#{TEAMS}").TextContent.Trim());
        Assert.Equal(["Art", "Engineering"], home.FindAll("#team-numbers-table tbody th").Select(name => name.TextContent.Trim()));
        Assert.Equal(["14", "3", "9", "2", "0", "4"], home.FindAll($"#team-numbers-table-{ART.TeamId} td").Select(cell => cell.TextContent.Trim()));
        Assert.Equal(late, Assert.Single(home.FindAll("#team-numbers-table .is-late")).GetAttribute("aria-label"));
        AssertFitsAPhone(home);
    }

    [Theory]
    [InlineData("en", "Includes private tasks and projects you can't see", "Includes private projects you can't see")]
    [InlineData("ar", "تشمل مهام ومشاريع خاصة لا يمكنك رؤيتها", "تشمل مشاريع خاصة لا يمكنك رؤيتها")]
    public void Numbers_that_count_private_work_the_reader_cannot_read_say_so(string code, string both, string projects)
    {
        UseLanguage(code);
        Server.Answer<IWidgetNumbersService, IReadOnlyList<TeamNumbers>>(service => service.GetTeamsAsync(default!, default), [ART with { HasHiddenTasks = true, HasHiddenProjects = true }]);
        Assert.Equal(both, Render<Home>().Find("#team-numbers-hidden").TextContent);

        Server.Answer<IWidgetNumbersService, IReadOnlyList<TeamNumbers>>(service => service.GetTeamsAsync(default!, default), [ART with { HasHiddenProjects = true }, ENGINEERING]);
        IRenderedComponent<Home> several = Render<Home>();

        Assert.Equal(projects, Assert.Single(several.FindAll("#team-numbers-table .hidden-work-note")).TextContent);
        Assert.Contains(projects, several.Find($"#team-numbers-table-{ART.TeamId} th").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(several);
    }

    [Theory]
    [InlineData("en", "My teams", "Other teams")]
    [InlineData("ar", "فرقي", "فرق أخرى")]
    public void The_list_of_teams_has_the_persons_own_first_is_searched_and_saves_each_tick(string code, string own, string others)
    {
        UseLanguage(code);
        IRenderedComponent<Home> home = Render<Home>();

        home.Find($"#{TEAMS}").Click();

        Assert.Equal($"{TEAMS}-search", _elements.Focused[^1]);
        Assert.Equal([own, others], home.FindAll($"#{TEAMS}-menu .picker-group").Select(group => group.TextContent));
        Assert.Equal(["Engineering", "Art", "الشخصيات", "Rigging"], home.FindAll($"#{TEAMS}-menu label.picker-option").Select(team => team.TextContent.Trim()));
        Assert.Equal("true", home.Find($"#{TEAMS}-own").GetAttribute("aria-pressed"));
        AssertFitsAPhone(home);

        home.Find($"#{TEAMS}-search").Input("ar");
        Assert.Equal(["Art"], home.FindAll($"#{TEAMS}-menu label.picker-option").Select(team => team.TextContent.Trim()));
        home.Find($"#{TEAMS}-team-{ART.TeamId}").Change(true);

        Assert.Equal("Art", home.Find($"#{TEAMS}").TextContent.Trim());
        Assert.Equal("14", home.Find("#team-number-open .number-value").TextContent);

        home.Find($"#{TEAMS}-search").Input(string.Empty);
        home.Find($"#{TEAMS}-team-{ENGINEERING.TeamId}").Change(true);
        Assert.Equal(2, home.FindAll("#team-numbers-table tbody tr").Count);
        home.Find($"#{TEAMS}-team-{ART.TeamId}").Change(false);
        Assert.Equal("Engineering", home.Find($"#{TEAMS}").TextContent.Trim());
        home.Find($"#{TEAMS}-own").Click();

        Assert.Empty(home.FindAll($"#{TEAMS}-menu"));
        Assert.Equal("5", home.Find("#team-number-open .number-value").TextContent);
        Assert.Equal([[ART.TeamId], [ENGINEERING.TeamId]], Ticked());
        Assert.Equal([ART.TeamId], Server.Sent<IHomePageService, WidgetTeamForm>(service => service.UntickTeamAsync(default!, default)).Select(form => form.TeamId));
        Assert.Single(Server.CallsTo<IHomePageService>(service => service.FollowOwnTeamsAsync(default!, default)));
    }

    [Fact]
    public void The_first_pick_of_someone_in_no_team_is_sent_whole_when_the_list_closes_and_each_later_tick_at_once()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => TeamRights.NONE));
        IRenderedComponent<Home> home = Render<Home>();

        home.Find($"#{TEAMS}").Click();
        home.Find($"#{TEAMS}-team-{DefaultServerAnswers.RIGGING}").Change(true);
        home.Find($"#{TEAMS}-team-{ART.TeamId}").Change(true);
        home.Find($"#{TEAMS}-team-{ENGINEERING.TeamId}").Change(true);
        home.Find($"#{TEAMS}-team-{DefaultServerAnswers.RIGGING}").Change(false);

        Assert.Equal("2 teams", home.Find($"#{TEAMS}").TextContent.Trim());
        Assert.Empty(Ticked());

        home.Find($"#{TEAMS}-search").KeyDown("Escape");

        Assert.Empty(home.FindAll($"#{TEAMS}-menu"));
        Assert.Equal([[ART.TeamId, ENGINEERING.TeamId]], Ticked());
        Assert.Equal(2, home.FindAll("#team-numbers-table tbody tr").Count);

        home.Find($"#{TEAMS}").Click();
        home.Find($"#{TEAMS}-team-{DefaultServerAnswers.RIGGING}").Change(true);

        Assert.Equal([[ART.TeamId, ENGINEERING.TeamId], [DefaultServerAnswers.RIGGING]], Ticked());
    }

    [Fact]
    public async Task A_first_pick_is_sent_when_Home_is_left_with_the_list_open()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => TeamRights.NONE));
        IRenderedComponent<Home> home = Render<Home>();
        home.Find($"#{TEAMS}").Click();
        home.Find($"#{TEAMS}-team-{ART.TeamId}").Change(true);

        await DisposeComponentsAsync();

        Assert.Equal([[ART.TeamId]], Ticked());
    }

    [Theory]
    [InlineData("en", "Pick teams", "Pick any teams to see their numbers here.")]
    [InlineData("ar", "اختر فرقًا", "اختر أي فرق لترى أرقامها هنا.")]
    public void Someone_in_no_team_is_asked_to_pick(string code, string choice, string words)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(TeamRole.Guest, TeamRight.None)));
        Server.Answer<IWidgetNumbersService, IReadOnlyList<TeamNumbers>>(service => service.GetTeamsAsync(default!, default), []);

        IRenderedComponent<Home> home = Render<Home>();
        home.Find($"#{TEAMS}").Click();

        Assert.Equal(choice, home.Find($"#{TEAMS}").TextContent.Trim());
        Assert.Equal(words, home.Find("#team-numbers-empty").TextContent.Trim());
        Assert.Empty(home.FindAll($"#{TEAMS}-own"));
        AssertFitsAPhone(home);
    }

    [Fact]
    public void A_refused_choice_of_teams_is_explained_and_leaves_the_Widget_as_it_was()
    {
        Server.Refuse<IHomePageService>(service => service.TickTeamsAsync(default!, default), Refusal.WidgetNotOnHomePage);
        IRenderedComponent<Home> home = Render<Home>();

        home.Find($"#{TEAMS}").Click();
        home.Find($"#{TEAMS}-team-{ART.TeamId}").Change(true);

        Assert.Contains("That widget is no longer on your Home.", home.Find("[role=alert]").TextContent);
        Assert.Equal("All my teams", home.Find($"#{TEAMS}").TextContent.Trim());
    }

    /// <summary>The ids of the teams each tick sent.</summary>
    private IEnumerable<List<long>> Ticked() => Server.Sent<IHomePageService, WidgetTeamsForm>(service => service.TickTeamsAsync(default!, default)).Select(form => form.TeamIds);

    private static SearchQuery QueryOf(IElement link) => SearchAddress.Read(new Uri(new Uri("http://localhost"), link.GetAttribute("href")).Query);

    private static IEnumerable<FilterField> FieldsOf(IElement link) => QueryOf(link).Where!.Conditions.Select(condition => condition.Field);
}
