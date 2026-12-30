using Bunit;
using Hasana.Application.Settings;
using Hasana.Application.Setup;
using Hasana.Application.Teams;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Organisations;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

/// <summary>The Daily routine in Organisation settings.</summary>
public sealed class DailyRoutineSettingsScreenTests : LocalisedContextBase
{
    /// <summary>The id of a team that is no longer there.</summary>
    private const long DELETED_TEAM = 987;

    private static readonly OrganisationSettings SETTINGS = new() { TimeZone = "Asia/Riyadh", WorkWeek = SetupForm.DEFAULT_WORK_WEEK, UploadCeilingMegabytes = 100 };

    [Theory]
    [InlineData("en", "Daily routine", "Who has the Daily routine", "Everyone but Guests", "Chosen teams", "Steps of the Daily routine", "Look at the Inbox", "Answer what waits")]
    [InlineData("ar", "الروتين اليومي", "من لديه الروتين اليومي", "الجميع ما عدا الضيوف", "فرق مختارة", "خطوات الروتين اليومي", "راجع الوارد", "أجب عما ينتظر الرد")]
    public void Once_turned_on_it_asks_for_whom_and_with_which_steps(string code, string title, string people, string everyone, string chosen, string steps, string inbox, string answers)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = Open(SETTINGS);
        Assert.Contains(title, page.Find("label:has(#daily-routine-on)").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll("#daily-routine-people, [id^=daily-routine-steps]"));

        page.Find("#daily-routine-on").Change(true);

        Assert.Equal(people, page.Find("label:has(#daily-routine-people) .label, label[for=daily-routine-people]").TextContent);
        Assert.Equal([everyone, chosen], page.FindAll("#daily-routine-people option").Select(option => option.TextContent));
        Assert.Equal(steps, page.Find("fieldset:has(#daily-routine-steps-Inbox) legend").TextContent);
        Assert.Equal([true, true, false, true, true], page.FindAll("[id^=daily-routine-steps-]").Select(step => step.HasAttribute("checked")));
        Assert.Contains(inbox, page.Find("label:has(#daily-routine-steps-Inbox)").TextContent, StringComparison.Ordinal);
        Assert.Contains(answers, page.Find("label:has(#daily-routine-steps-Answers)").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void The_chosen_teams_and_steps_are_sent()
    {
        IRenderedComponent<OrganisationSettingsPage> page = Open(SETTINGS);
        page.Find("#daily-routine-on").Change(true);
        page.Find("#daily-routine-people").Change("1");
        page.Pick("daily-routine-teams", 0);
        page.Find("#daily-routine-steps-Answers").Change(true);
        page.Find("#daily-routine-steps-Inbox").Change(false);

        page.Find("form").Submit();

        OrganisationSettingValues sent = Assert.Single(Sent()).ToEdit().After;
        Assert.Equal((true, DailyRoutineAudience.ChosenTeams), (sent.IsDailyRoutineOn, sent.DailyRoutineAudience));
        Assert.Equal([DefaultServerAnswers.ART], sent.DailyRoutineTeamIds);
        Assert.Equal([DailyRoutineStep.LateTasks, DailyRoutineStep.Answers, DailyRoutineStep.PlannedWork, DailyRoutineStep.TodaysUpdate], sent.DailyRoutineSteps);
    }

    [Theory]
    [InlineData("en", "Choose at least one step for the Daily routine.", "Choose at least one team that has the Daily routine.")]
    [InlineData("ar", "اختر خطوة واحدة على الأقل للروتين اليومي.", "اختر فريقًا واحدًا على الأقل يكون لديه الروتين اليومي.")]
    public void Without_a_step_or_a_team_it_is_not_sent_and_says_why(string code, string withoutStep, string withoutTeam)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = Open(SETTINGS);
        page.Find("#daily-routine-on").Change(true);
        page.Find("#daily-routine-people").Change("1");
        foreach (DailyRoutineStep step in new[] { DailyRoutineStep.Inbox, DailyRoutineStep.LateTasks, DailyRoutineStep.PlannedWork, DailyRoutineStep.TodaysUpdate })
            page.Find($"#daily-routine-steps-{step}").Change(false);

        page.Find("form").Submit();

        Assert.Empty(Sent());
        Assert.Equal(withoutStep, page.Find("#daily-routine-steps-refusal").TextContent);
        Assert.Equal(withoutTeam, page.Find("#daily-routine-teams-refusal").TextContent);
        page.Pick("daily-routine-teams", 0);
        Assert.Empty(page.FindAll("#daily-routine-teams-refusal"));
    }

    [Theory]
    [InlineData("en", "Nobody has the Daily routine now", "Retired")]
    [InlineData("ar", "لا أحد لديه الروتين اليومي الآن", "موقوف")]
    public void It_says_that_nobody_has_it_once_every_chosen_team_is_gone(string code, string words, string retired)
    {
        UseLanguage(code);
        TeamList teams = DefaultServerAnswers.TEAM_LIST;
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), teams with { Teams = teams.Teams.Select(team => team.Retired(team.Id == DefaultServerAnswers.ART)).ToList() });

        IRenderedComponent<OrganisationSettingsPage> page = Open(SETTINGS with { IsDailyRoutineOn = true, DailyRoutineAudience = DailyRoutineAudience.ChosenTeams, DailyRoutineTeamIds = [DefaultServerAnswers.ART, DELETED_TEAM] });

        Assert.StartsWith(words, page.Find("#daily-routine-teams-gone").TextContent, StringComparison.Ordinal);
        Assert.Contains(retired, Assert.Single(page.FindAll("#daily-routine-teams-picked li")).TextContent, StringComparison.Ordinal);
        page.Pick("daily-routine-teams", 1);
        Assert.Empty(page.FindAll("#daily-routine-teams-gone"));
        page.Find("form").Submit();
        Assert.Equal([DefaultServerAnswers.ART, DefaultServerAnswers.CHARACTERS], Assert.Single(Sent()).DailyRoutineTeamIds);
    }

    [Theory]
    [InlineData("en", "Off", "On", "Everyone but Guests", "Chosen teams: Art, Print", "Look at the Inbox, Deal with late tasks", "Answer what waits")]
    [InlineData("ar", "متوقف", "قيد التشغيل", "الجميع ما عدا الضيوف", "فرق مختارة: Art، Print", "راجع الوارد، عالج المهام المتأخرة", "أجب عما ينتظر الرد")]
    public void The_change_list_tells_each_change_in_words(string code, params string[] words)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
        [
            new SettingChange { Setting = OrganisationSetting.DailyRoutine, From = ["False"], To = ["True"], ChangedBy = "Huda" },
            new SettingChange { Setting = OrganisationSetting.DailyRoutinePeople, From = ["Everyone"], To = ["ChosenTeams", "Art", "Print"], ChangedBy = "Huda" },
            new SettingChange { Setting = OrganisationSetting.DailyRoutineSteps, From = ["Inbox", "LateTasks"], To = ["Answers"], ChangedBy = "Huda" },
        ]);

        IRenderedComponent<OrganisationSettingsPage> page = Open(SETTINGS);

        Assert.Equal(words, page.FindAll("#change-list ol dd").Select(value => Flat(value.TextContent).Trim().Replace("\u2068", "").Replace("\u2069", "")));
    }

    private IReadOnlyList<OrganisationSettingsForm> Sent() => Server.Sent<IOrganisationSettingsService, OrganisationSettingsForm>(service => service.ChangeAsync(default!, default));

    private IRenderedComponent<OrganisationSettingsPage> Open(OrganisationSettings settings)
    {
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), settings);
        return Render<OrganisationSettingsPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));
    }
}
