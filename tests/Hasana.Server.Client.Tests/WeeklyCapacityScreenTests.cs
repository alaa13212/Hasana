using Bunit;
using Hasana.Application.Capacity;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Teams;
using Hasana.Domain.Capacity;
using Hasana.Domain.Organisations;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

public sealed class WeeklyCapacityScreenTests : LocalisedContextBase
{
    private static readonly IReadOnlyList<WeeklyCapacityLine> SARA_LINES =
    [
        new WeeklyCapacityLine(WeeklyCapacityMeasure.TASK_COUNT, 6m, 3m),
        new WeeklyCapacityLine(WeeklyCapacityMeasure.OfNumber("Story points"), 20m, null),
    ];

    [Theory]
    [InlineData("en", "Weekly capacity", "Task count")]
    [InlineData("ar", "السعة الأسبوعية", "عدد المهام")]
    public void The_Organisation_settings_page_lists_each_measure_in_its_language(string code, string heading, string tasks)
    {
        UseLanguage(code);

        IRenderedComponent<OrganisationSettingsPage> page = RenderSettings();

        Assert.Equal(heading, page.Find("#weekly-capacity h2").TextContent);
        Assert.Equal(tasks, page.Find("#weekly-capacity-defaults-0 p").TextContent.Trim());
        Assert.Equal("6", page.Find("#weekly-capacity-defaults-0-value").GetAttribute("value"));
        Assert.Equal("Story points", page.Find("#weekly-capacity-defaults-1 bdi").TextContent);
        Assert.Equal("", page.Find("#weekly-capacity-defaults-1-value").GetAttribute("value"));
        Assert.Empty(page.FindAll("#weekly-capacity-defaults-1 .text-sm"));
    }

    [Theory]
    [InlineData("en", "Effort (hours)", "Effort (hours): 37h 30m")]
    [InlineData("ar", "Effort (بالساعات)", "Effort (بالساعات): 37 س 30 د")]
    public void The_capacity_of_a_Duration_field_is_set_in_hours_and_its_changes_read_as_hours_and_minutes(string code, string name, string changed)
    {
        UseLanguage(code);
        Server.Answer<IWeeklyCapacityService, IReadOnlyList<WeeklyCapacityLine>>(service => service.GetDefaultsAsync(default), [new WeeklyCapacityLine(WeeklyCapacityMeasure.OfDuration("Effort"), 40, null)]);
        IRenderedComponent<OrganisationSettingsPage> page = RenderSettings();
        Assert.Equal(name, Plain(page.Find("#weekly-capacity-defaults-0 p").TextContent));

        page.Find("#weekly-capacity-defaults-0-value").Change("37.5");

        page.WaitForAssertion(() => Assert.Equal((WeeklyCapacityMeasureKind.DurationField, "Effort", 37.5m),
            Assert.Single(Server.Sent<IWeeklyCapacityService, DefaultWeeklyCapacityForm>(service => service.SetDefaultAsync(default!, default)).Select(form => (form.Kind, form.FieldName, form.Value!.Value)))));
        IRenderedComponent<SettingChangeList> changes = Render<SettingChangeList>(parameters => parameters.Add(list => list.Changes,
            [new SettingChange { Setting = OrganisationSetting.WeeklyCapacity, From = ["Effort", "40", "DurationField"], To = ["Effort", "37.5", "DurationField"], ChangedBy = "Huda" }]));
        Assert.Contains(changed, Plain(changes.Find("ol").TextContent), StringComparison.Ordinal);

        static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Trim();
    }

    [Fact]
    public void Typing_a_default_sends_it_and_emptying_a_field_default_removes_it()
    {
        UseLanguage("en");
        IRenderedComponent<OrganisationSettingsPage> page = RenderSettings();

        page.Find("#weekly-capacity-defaults-0-value").Change("8");
        page.Find("#weekly-capacity-defaults-1-value").Change("12.5");
        page.Find("#weekly-capacity-defaults-1-value").Change("");

        page.WaitForAssertion(() => Assert.Equal([(WeeklyCapacityMeasureKind.TaskCount, (decimal?)8m), (WeeklyCapacityMeasureKind.NumberField, 12.5m), (WeeklyCapacityMeasureKind.NumberField, null)],
            Server.Sent<IWeeklyCapacityService, DefaultWeeklyCapacityForm>(service => service.SetDefaultAsync(default!, default)).Select(form => (form.Kind, form.Value))));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_capacity_typed_in_Arabic_digits_is_saved_and_shows_in_Western_digits(string code)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = RenderSettings();

        page.Find("#weekly-capacity-defaults-1-value").Change("٣");
        page.Find("#weekly-capacity-defaults-0-value").Input("٦");
        page.Find("#weekly-capacity-defaults-0-value").Change("٦");

        page.WaitForAssertion(() => Assert.Equal([3m, 6m],
            Server.Sent<IWeeklyCapacityService, DefaultWeeklyCapacityForm>(service => service.SetDefaultAsync(default!, default)).Select(form => form.Value)));
        page.WaitForAssertion(() => Assert.Equal("6", page.Find("#weekly-capacity-defaults-0-value").GetAttribute("value")));
        Assert.Equal(("text", "decimal"), (page.Find("#weekly-capacity-defaults-0-value").GetAttribute("type"), page.Find("#weekly-capacity-defaults-0-value").GetAttribute("inputmode")));
    }

    [Theory]
    [InlineData("en", "Use a number from 0, and a whole number for tasks.")]
    [InlineData("ar", "استخدم رقمًا من 0، وعددًا صحيحًا للمهام.")]
    public void Text_that_is_no_number_stays_with_a_message_and_is_not_sent(string code, string why)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = RenderSettings();

        page.Find("#weekly-capacity-defaults-0-value").Change("many");

        Assert.Equal(why, page.Find("#weekly-capacity-defaults-0 [role=alert]").TextContent);
        Assert.Equal("many", page.Find("#weekly-capacity-defaults-0-value").GetAttribute("value"));
        Assert.Empty(Server.CallsTo<IWeeklyCapacityService>(service => service.SetDefaultAsync(default!, default)));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_refused_default_says_why()
    {
        UseLanguage("en");
        Server.Refuse<IWeeklyCapacityService>(service => service.SetDefaultAsync(default!, default), Refusal.InvalidWeeklyCapacity);
        IRenderedComponent<OrganisationSettingsPage> page = RenderSettings();

        page.Find("#weekly-capacity-defaults-0-value").Change("-1");

        page.WaitForAssertion(() => Assert.Equal("Use a number from 0, and a whole number for tasks.", page.Find("#weekly-capacity [role=alert]").TextContent));

        page.Find("#weekly-capacity-defaults-0-value").Change("many");

        page.WaitForAssertion(() => Assert.Single(page.FindAll("#weekly-capacity [role=alert]")));
    }

    [Fact]
    public void A_manager_of_the_team_opens_a_members_capacity_and_overrides_it_or_returns_to_the_default()
    {
        UseLanguage("en");
        AnswerSara();
        IRenderedComponent<TeamPage> page = RenderTeam();
        long sara = DefaultServerAnswers.SAAD.Id;

        Assert.Equal("Capacity: 3", page.Find($"#capacity-{sara}-open .cell-words").TextContent);
        Assert.Equal("Default 6", page.Find($"#capacity-{sara}-rows-0 p.text-sm").TextContent);
        Assert.Equal("3", page.Find($"#capacity-{sara}-rows-0-value").GetAttribute("value"));
        Assert.Equal("20", page.Find($"#capacity-{sara}-rows-1-value").GetAttribute("placeholder"));

        page.Find($"#capacity-{sara}-rows-1-value").Change("15.5");
        page.Find($"#capacity-{sara}-rows-0-clear").Click();

        page.WaitForAssertion(() => Assert.Equal([(sara, WeeklyCapacityMeasureKind.NumberField, (decimal?)15.5m), (sara, WeeklyCapacityMeasureKind.TaskCount, null)],
            Server.Sent<IWeeklyCapacityService, MemberWeeklyCapacityForm>(service => service.SetOverrideAsync(default!, default)).Select(form => (form.PersonId, form.Kind, form.Value))));
    }

    [Fact]
    public void A_member_who_does_not_manage_the_team_sees_no_capacity_to_set()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(TeamRole.Dispatcher, TeamRight.Dispatch | TeamRight.WorkOnProjects)));

        IRenderedComponent<TeamPage> page = Render<TeamPage>(parameters => parameters.Add(team => team.TeamId, DefaultServerAnswers.CHARACTERS));
        page.WaitForElement("#members li");
        Assert.Empty(page.FindAll("[id^=capacity-]"));
        Server.ClearCalls();

        IRenderedComponent<TeamPage> again = Render<TeamPage>(parameters => parameters.Add(team => team.TeamId, DefaultServerAnswers.CHARACTERS));

        Assert.Empty(again.FindAll("[id^=capacity-]"));
        Assert.Empty(Server.CallsTo<IWeeklyCapacityService>(service => service.GetForTeamAsync(0, default)));
    }

    [Fact]
    public void A_Guest_of_the_team_has_no_capacity_to_set()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, IReadOnlyList<TeamMember>>(service => service.GetMembersAsync(0, default),
            [new TeamMember(DefaultServerAnswers.SAAD.Id, DefaultServerAnswers.SAAD.Name, TeamRole.Lead), new TeamMember(DefaultServerAnswers.MONA.Id, DefaultServerAnswers.MONA.Name, TeamRole.Guest)]);
        Server.Answer<IWeeklyCapacityService, IReadOnlyList<MemberWeeklyCapacities>>(service => service.GetForTeamAsync(0, default),
            [new MemberWeeklyCapacities(DefaultServerAnswers.SAAD.Id, SARA_LINES), new MemberWeeklyCapacities(DefaultServerAnswers.MONA.Id, SARA_LINES)]);

        IRenderedComponent<TeamPage> page = RenderTeam();

        Assert.NotEmpty(page.FindAll($"#role-{DefaultServerAnswers.MONA.Id}"));
        Assert.Empty(page.FindAll($"[id^=capacity-{DefaultServerAnswers.MONA.Id}]"));
    }

    [Fact]
    public void A_refused_override_says_why()
    {
        UseLanguage("en");
        AnswerSara();
        Server.Refuse<IWeeklyCapacityService>(service => service.SetOverrideAsync(default!, default), Refusal.WeeklyCapacityChangeNotAllowed);
        IRenderedComponent<TeamPage> page = RenderTeam();
        long sara = DefaultServerAnswers.SAAD.Id;

        page.Find($"#capacity-{sara}-rows-0-value").Change("4");

        page.WaitForAssertion(() => Assert.Equal("Only a workspace admin or a lead of one of the member's teams can set their weekly capacity.", page.Find($"#capacity-{sara} [role=alert]").TextContent));
    }

    [Theory]
    [InlineData("en", "Capacity: 3", "Weekly capacity of \u2068Sara Al-Qahtani\u2069")]
    [InlineData("ar", "السعة: 3", "السعة الأسبوعية لـ \u2068Sara Al-Qahtani\u2069")]
    public void A_workspace_admin_sets_a_capacity_from_the_People_page(string code, string button, string title)
    {
        UseLanguage(code);
        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default),
            [new ListedPerson(7, "Sara Al-Qahtani", "sara@alnoor.example", false, false)]);
        Server.Answer<IWeeklyCapacityService, IReadOnlyList<MemberWeeklyCapacities>>(service => service.GetForWorkspaceAsync(default), [new MemberWeeklyCapacities(7, SARA_LINES)]);

        IRenderedComponent<PeoplePage> page = Render<PeoplePage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));
        page.WaitForElement("#capacity-7-rows-0-value");
        Assert.Equal(button, page.Find("#capacity-7-open .cell-words").TextContent);

        page.Find("#capacity-7-rows-0-value").Change("5");

        Assert.Equal(title, page.Find("#capacity-7 h2").TextContent);
        page.WaitForAssertion(() => Assert.Equal(5m, Assert.Single(Server.Sent<IWeeklyCapacityService, MemberWeeklyCapacityForm>(service => service.SetOverrideAsync(default!, default))).Value));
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
        page.WaitForElement("#weekly-capacity-defaults-0-value");
        return page;
    }

    private IRenderedComponent<TeamPage> RenderTeam()
    {
        IRenderedComponent<TeamPage> page = Render<TeamPage>(parameters => parameters.Add(team => team.TeamId, DefaultServerAnswers.CHARACTERS));
        page.WaitForElement($"#capacity-{DefaultServerAnswers.SAAD.Id}-rows-0-value");
        return page;
    }

    private void AnswerSara() =>
        Server.Answer<IWeeklyCapacityService, long, IReadOnlyList<MemberWeeklyCapacities>>(service => service.GetForTeamAsync(0, default),
            _ => [new MemberWeeklyCapacities(DefaultServerAnswers.SAAD.Id, SARA_LINES)]);
}
