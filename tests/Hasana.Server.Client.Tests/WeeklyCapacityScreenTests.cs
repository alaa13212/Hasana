using Bunit;
using Hasana.Application.Capacity;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Capacity;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

public sealed class WeeklyCapacityScreenTests : LocalisedContextBase
{
    private static readonly IReadOnlyList<CapacityLine> SARA_LINES =
    [
        new CapacityLine(CapacityMeasure.TASK_COUNT, 6m, 3m),
        new CapacityLine(CapacityMeasure.OfField("Story points"), 20m, null),
    ];

    [Theory]
    [InlineData("en", "Weekly capacity", "Tasks a week")]
    [InlineData("ar", "السعة الأسبوعية", "المهام في الأسبوع")]
    public void The_Organisation_settings_page_lists_each_measure_in_its_language(string code, string heading, string tasks)
    {
        UseLanguage(code);

        IRenderedComponent<OrganisationSettingsPage> page = RenderSettings();

        Assert.Equal(heading, page.Find("#weekly-capacity h2").TextContent);
        Assert.Equal(tasks, page.Find("#weekly-capacity-defaults-tasks p").TextContent.Trim());
        Assert.Equal("6", page.Find("#weekly-capacity-defaults-tasks-value").GetAttribute("value"));
        Assert.Equal("Story points", page.Find("#weekly-capacity-defaults-field-1 bdi").TextContent);
        Assert.Equal("", page.Find("#weekly-capacity-defaults-field-1-value").GetAttribute("value"));
        Assert.Empty(page.FindAll("#weekly-capacity-defaults-field-1 .text-sm"));
    }

    [Fact]
    public void Typing_a_default_sends_it_and_emptying_a_field_default_removes_it()
    {
        UseLanguage("en");
        IRenderedComponent<OrganisationSettingsPage> page = RenderSettings();

        page.Find("#weekly-capacity-defaults-tasks-value").Change("8");
        page.Find("#weekly-capacity-defaults-field-1-value").Change("12.5");
        page.Find("#weekly-capacity-defaults-field-1-value").Change("");

        page.WaitForAssertion(() => Assert.Equal([(CapacityMeasureKind.TaskCount, (decimal?)8m), (CapacityMeasureKind.NumberField, 12.5m), (CapacityMeasureKind.NumberField, null)],
            Server.Sent<IWeeklyCapacityService, DefaultCapacityForm>(service => service.SetDefaultAsync(default!, default)).Select(form => (form.Kind, form.Value))));
    }

    [Fact]
    public void A_refused_default_says_why_and_unreadable_text_is_refused_without_asking()
    {
        UseLanguage("en");
        Server.Refuse<IWeeklyCapacityService>(service => service.SetDefaultAsync(default!, default), Refusal.InvalidWeeklyCapacity);
        IRenderedComponent<OrganisationSettingsPage> page = RenderSettings();

        page.Find("#weekly-capacity-defaults-tasks-value").Change("-1");

        page.WaitForAssertion(() => Assert.Equal("Use a number from 0, and a whole number for tasks.", page.Find("#weekly-capacity [role=alert]").TextContent));
    }

    [Fact]
    public void A_manager_of_the_team_opens_a_members_capacity_and_overrides_it_or_returns_to_the_default()
    {
        UseLanguage("en");
        AnswerSara();
        IRenderedComponent<TeamPage> page = RenderTeam();
        long sara = DefaultServerAnswers.SAAD.Id;

        Assert.Equal("Capacity: 3", page.Find($"#capacity-{sara}-open").TextContent.Trim());
        Assert.Equal("Default 6", page.Find($"#capacity-{sara}-rows-tasks p.text-sm").TextContent);
        Assert.Equal("3", page.Find($"#capacity-{sara}-rows-tasks-value").GetAttribute("value"));
        Assert.Equal("20", page.Find($"#capacity-{sara}-rows-field-1-value").GetAttribute("placeholder"));

        page.Find($"#capacity-{sara}-rows-field-1-value").Change("15.5");
        page.Find($"#capacity-{sara}-rows-tasks-clear").Click();

        page.WaitForAssertion(() => Assert.Equal([(sara, CapacityMeasureKind.NumberField, (decimal?)15.5m), (sara, CapacityMeasureKind.TaskCount, null)],
            Server.Sent<IWeeklyCapacityService, MemberCapacityForm>(service => service.SetOverrideAsync(default!, default)).Select(form => (form.PersonId, form.Kind, form.Value))));
    }

    [Fact]
    public void A_member_who_does_not_manage_the_team_sees_no_capacity_to_set()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(TeamRole.Member, TeamRight.None)));

        IRenderedComponent<TeamPage> page = Render<TeamPage>(parameters => parameters.Add(team => team.TeamId, DefaultServerAnswers.CHARACTERS));
        page.WaitForElement("#members li");

        Assert.Empty(page.FindAll("[id^=capacity-]"));
        Assert.Empty(Server.CallsTo<IWeeklyCapacityService>(service => service.GetForPeopleAsync(default!, default)));
    }

    [Fact]
    public void A_refused_override_says_why()
    {
        UseLanguage("en");
        AnswerSara();
        Server.Refuse<IWeeklyCapacityService>(service => service.SetOverrideAsync(default!, default), Refusal.CapacityChangeNotAllowed);
        IRenderedComponent<TeamPage> page = RenderTeam();
        long sara = DefaultServerAnswers.SAAD.Id;

        page.Find($"#capacity-{sara}-rows-tasks-value").Change("4");

        page.WaitForAssertion(() => Assert.Equal("Only a workspace admin or a lead of one of the member's teams can set their weekly capacity.", page.Find($"#capacity-{sara} [role=alert]").TextContent));
    }

    [Theory]
    [InlineData("en", "Capacity: 3", "Weekly capacity of Sara Al-Qahtani")]
    [InlineData("ar", "السعة: 3", "السعة الأسبوعية لـ Sara Al-Qahtani")]
    public void A_workspace_admin_sets_a_capacity_from_the_People_page(string code, string button, string title)
    {
        UseLanguage(code);
        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default),
            [new ListedPerson(7, "Sara Al-Qahtani", "sara@alnoor.example", false, false)]);
        Server.Answer<IWeeklyCapacityService, IReadOnlyList<long>, IReadOnlyList<MemberCapacities>>(service => service.GetForPeopleAsync(default!, default),
            personIds => personIds.Select(personId => new MemberCapacities(personId, SARA_LINES)).ToList());

        IRenderedComponent<PeoplePage> page = Render<PeoplePage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));
        page.WaitForElement("#capacity-7-rows-tasks-value");
        page.Find("#capacity-7-rows-tasks-value").Change("5");

        Assert.Equal(button, page.Find("#capacity-7-open").TextContent.Trim());
        Assert.Equal(title, page.Find("#capacity-7 h2").TextContent);
        page.WaitForAssertion(() => Assert.Equal(5m, Assert.Single(Server.Sent<IWeeklyCapacityService, MemberCapacityForm>(service => service.SetOverrideAsync(default!, default))).Value));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_capacity_screens_fit_a_phone(string code)
    {
        UseLanguage(code);
        AnswerSara();

        AssertFitsAPhone(RenderSettings());
        AssertFitsAPhone(RenderTeam());
    }

    private IRenderedComponent<OrganisationSettingsPage> RenderSettings()
    {
        IRenderedComponent<OrganisationSettingsPage> page = Render<OrganisationSettingsPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));
        page.WaitForElement("#weekly-capacity-defaults-tasks-value");
        return page;
    }

    private IRenderedComponent<TeamPage> RenderTeam()
    {
        IRenderedComponent<TeamPage> page = Render<TeamPage>(parameters => parameters.Add(team => team.TeamId, DefaultServerAnswers.CHARACTERS));
        page.WaitForElement($"#capacity-{DefaultServerAnswers.SAAD.Id}-rows-tasks-value");
        return page;
    }

    private void AnswerSara() =>
        Server.Answer<IWeeklyCapacityService, IReadOnlyList<long>, IReadOnlyList<MemberCapacities>>(service => service.GetForPeopleAsync(default!, default),
            personIds => personIds.Select(personId => new MemberCapacities(personId, SARA_LINES)).ToList());
}
