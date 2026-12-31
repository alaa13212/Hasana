using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Setup;
using Hasana.Application.Teams;
using Hasana.Domain.Calendar;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Organisations;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The Daily routine in Organisation settings.</summary>
public sealed class DailyRoutineSettingsScreenTests : LocalisedContextBase
{
    /// <summary>The id of a team that is no longer there.</summary>
    private const long DELETED_TEAM = 987;

    private static readonly DateOnly TODAY = new(2026, 12, 8);

    private static readonly OrganisationSettings SETTINGS = new() { TimeZone = "Asia/Riyadh", WorkWeek = SetupForm.DEFAULT_WORK_WEEK, UploadCeilingMegabytes = 100 };

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    private WorkingCalendar Calendar => new(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), _clock);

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
    [InlineData("en", "Deadline of the Daily routine", "Reminder of the Daily routine", "Skip dates of the Daily routine", "No reminder", "15 minutes before", "30 minutes before", "1 hour before")]
    [InlineData("ar", "موعد إنهاء الروتين اليومي", "التذكير بالروتين اليومي", "أيام بلا روتين يومي", "بلا تذكير", "قبل الموعد بـ 15 دقيقة", "قبل الموعد بـ 30 دقيقة", "قبل الموعد بساعة")]
    public void It_asks_for_the_deadline_the_reminder_and_the_Skip_dates(string code, string deadline, string reminder, string skipDates, params string[] reminders)
    {
        UseLanguage(code);

        IRenderedComponent<OrganisationSettingsPage> page = Open(SETTINGS with { IsDailyRoutineOn = true });

        Assert.Equal(deadline, page.Find("label[for=daily-routine-deadline]").TextContent.Trim());
        Assert.StartsWith("13:00", page.Find("#daily-routine-deadline").GetAttribute("value"), StringComparison.Ordinal);
        Assert.Contains(reminder, page.Find("label:has(#daily-routine-reminder), label[for=daily-routine-reminder]").TextContent, StringComparison.Ordinal);
        Assert.Equal(reminders, page.FindAll("#daily-routine-reminder option").Select(option => option.TextContent));
        Assert.Equal("2", page.Find("#daily-routine-reminder option[selected]").GetAttribute("value"));
        Assert.Contains(skipDates, page.Markup, StringComparison.Ordinal);
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task The_deadline_the_reminder_and_the_Skip_dates_are_sent()
    {
        IRenderedComponent<OrganisationSettingsPage> page = Open(SETTINGS with { IsDailyRoutineOn = true, DailyRoutineSkipDates = [TODAY.AddDays(1), TODAY.AddDays(9)] });
        page.Find("#daily-routine-deadline").Change("14:45");
        page.Find("#daily-routine-reminder").Change("1");
        await page.Find($"#daily-routine-skip-dates-remove-{TODAY.AddDays(1):yyyy-MM-dd}").ClickAsync(new MouseEventArgs());

        page.Find("form").Submit();

        OrganisationSettingValues sent = Assert.Single(Sent()).ToEdit().After;
        Assert.Equal((new TimeOnly(14, 45), DailyRoutineReminder.QuarterHour), (sent.DailyRoutineDeadline, sent.DailyRoutineReminder));
        Assert.Equal([TODAY.AddDays(9)], sent.DailyRoutineSkipDates);
    }

    [Theory]
    [InlineData("en", "That date has passed. Choose today or a later date.", "Add a date")]
    [InlineData("ar", "مضى هذا التاريخ. اختر اليوم أو تاريخًا بعده.", "إضافة تاريخ")]
    public async Task A_passed_Skip_date_is_not_added_and_says_why_and_today_is(string code, string words, string offer)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = Open(SETTINGS with { IsDailyRoutineOn = true });

        await PickSkipDateAsync(page, TODAY.AddDays(-1));
        Assert.Empty(page.FindAll("#daily-routine-skip-dates-picked li"));
        Assert.Equal(offer, page.Find("#daily-routine-skip-dates").TextContent.Trim());
        Assert.Contains(page.FindAll("[role=alert]"), alert => alert.TextContent.Contains(words, StringComparison.Ordinal));
        await PickSkipDateAsync(page, TODAY);
        await page.Find($"#daily-routine-skip-dates-remove-{TODAY:yyyy-MM-dd}").ClickAsync(new MouseEventArgs());
        await PickSkipDateAsync(page, TODAY);

        Assert.Single(page.FindAll("#daily-routine-skip-dates-picked li"));
        Assert.Equal(offer, page.Find("#daily-routine-skip-dates").TextContent.Trim());
        Assert.DoesNotContain(page.FindAll("[role=alert]"), alert => alert.TextContent.Contains(words, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("en", "The reminder, or the deadline when there is none, must come after the Reminder hour. Choose a later deadline or an earlier Reminder hour.")]
    [InlineData("ar", "يجب أن يأتي التذكير، أو موعد الإنهاء إن لم يكن هناك تذكير، بعد ساعة التذكير. اختر موعدًا متأخرًا أكثر أو ساعة تذكير أبكر.")]
    public void A_reminder_before_the_Reminder_hour_is_not_sent_and_says_why_until_an_answer_makes_room(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = Open(SETTINGS with { IsDailyRoutineOn = true });
        page.Find("#daily-routine-deadline").Change("08:30");

        page.Find("form").Submit();

        Assert.Empty(Sent());
        Assert.Equal(words, page.Find("#daily-routine-deadline-refusal").TextContent);
        Assert.Equal(words, page.Find("#daily-routine-preview p").TextContent);
        page.Find("#daily-routine-reminder").Change("1");
        Assert.Empty(page.FindAll("#daily-routine-deadline-refusal"));
    }

    [Theory]
    [InlineData("en", "0", "8:00|The ring appears with 4 steps, without a message.", "13:00|The deadline passes without a reminder. The routine can still be finished until midnight.")]
    [InlineData("en", "1", "8:00|The ring appears with 4 steps, without a message.", "12:45|If something is left, the ring takes the warning colour and one message goes out through their notice channels.", "13:00|It goes quiet. The routine can still be finished until midnight.")]
    [InlineData("en", "2", "8:00|The ring appears with 4 steps, without a message.", "12:30|If something is left, the ring takes the warning colour and one message goes out through their notice channels.", "13:00|It goes quiet. The routine can still be finished until midnight.")]
    [InlineData("en", "3", "8:00|The ring appears with 4 steps, without a message.", "12:00|If something is left, the ring takes the warning colour and one message goes out through their notice channels.", "13:00|It goes quiet. The routine can still be finished until midnight.")]
    [InlineData("ar", "3", "8:00|تظهر الحلقة وفيها 4 خطوات من دون أي رسالة.", "12:00|إن بقي شيء، تأخذ الحلقة لون التنبيه وتصل رسالة واحدة عبر قنوات الإشعارات.", "13:00|يهدأ كل شيء. ويمكن إنهاء الروتين حتى منتصف الليل.")]
    public void The_preview_tells_a_persons_day_as_the_form_stands(string code, string reminder, params string[] moments)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = Open(SETTINGS with { IsDailyRoutineOn = true });

        page.Find("#daily-routine-reminder").Change(reminder);

        Assert.Equal(moments, MomentsOf(page).SkipLast(1).Select(moment => moment.TrimStart('0')));
        Assert.Empty(Sent());
    }

    [Theory]
    [InlineData("en", "The Daily routine is off: nobody sees a ring or gets a reminder.", "The ring appears with 1 step, without a message.")]
    [InlineData("ar", "الروتين اليومي متوقف: لا تظهر الحلقة لأحد ولا يصل أي تذكير.", "تظهر الحلقة بخطوة واحدة من دون أي رسالة.")]
    public void The_preview_follows_the_switch_and_the_steps(string code, string off, string oneStep)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = Open(SETTINGS);
        Assert.Equal(off, page.Find("#daily-routine-preview p").TextContent);

        page.Find("#daily-routine-on").Change(true);
        page.Find("#daily-routine-steps-Inbox").Change(false);
        page.Find("#daily-routine-steps-LateTasks").Change(false);
        page.Find("#daily-routine-steps-TodaysUpdate").Change(false);

        Assert.EndsWith(oneStep, MomentsOf(page)[0], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "13:00", "14:45", "30 minutes before", "No reminder", "None", "25 Dec 2026")]
    [InlineData("ar", "13:00", "14:45", "قبل الموعد بـ 30 دقيقة", "بلا تذكير", "لا شيء", "25 ديسمبر 2026")]
    public void The_change_list_tells_the_times_and_Skip_dates_in_words(string code, params string[] words)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
        [
            new SettingChange { Setting = OrganisationSetting.DailyRoutineDeadline, From = ["13:00"], To = ["14:45"], ChangedBy = "Huda" },
            new SettingChange { Setting = OrganisationSetting.DailyRoutineReminder, From = ["HalfHour"], To = ["None"], ChangedBy = "Huda" },
            new SettingChange { Setting = OrganisationSetting.DailyRoutineSkipDates, From = [], To = ["2026-12-25"], ChangedBy = "Huda" },
        ]);

        IRenderedComponent<OrganisationSettingsPage> page = Open(SETTINGS);

        Assert.Equal(words, page.FindAll("#change-list ol dd").Select(value => Flat(value.TextContent).Trim().Replace("\u2068", "").Replace("\u2069", "")));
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

    [Fact]
    public async Task An_added_Skip_date_stays_when_the_day_turns_and_a_save_is_refused_for_another_setting()
    {
        OrganisationSettings settings = SETTINGS with { IsDailyRoutineOn = true, DailyRoutineSkipDates = [TODAY, TODAY.AddDays(2)] };
        IRenderedComponent<OrganisationSettingsPage> page = Open(settings);
        await PickSkipDateAsync(page, TODAY.AddDays(5));
        page.Find("#member-capacity").Change("8");
        _clock.Advance(TimeSpan.FromDays(1));
        Server.Refuse<IOrganisationSettingsService>(service => service.ChangeAsync(default!, default), Refusal.OrganisationSettingChangedMeanwhile);
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), settings with { MemberCapacity = 7, DailyRoutineSkipDates = [TODAY.AddDays(2)] });

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("7", page.Find("#member-capacity").GetAttribute("value")));
        Server.Answer<IOrganisationSettingsService>(service => service.ChangeAsync(default!, default));
        page.Find("form").Submit();
        OrganisationSettingsForm sent = Sent()[^1];
        Assert.Equal([TODAY.AddDays(2)], sent.Before.DailyRoutineSkipDates);
        Assert.Equal([TODAY.AddDays(2), TODAY.AddDays(5)], sent.DailyRoutineSkipDates);
    }

    [Theory]
    [InlineData("en", "Choose at least one team that has the Daily routine.")]
    [InlineData("ar", "اختر فريقًا واحدًا على الأقل يكون لديه الروتين اليومي.")]
    public async Task The_preview_shows_no_day_for_chosen_teams_while_none_that_takes_work_is_picked(string code, string words)
    {
        UseLanguage(code);
        TeamList teams = DefaultServerAnswers.TEAM_LIST;
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), teams with { Teams = teams.Teams.Select(team => team.Retired(team.Id == DefaultServerAnswers.ART)).ToList() });
        IRenderedComponent<OrganisationSettingsPage> page = Open(SETTINGS with { IsDailyRoutineOn = true, DailyRoutineAudience = DailyRoutineAudience.ChosenTeams, DailyRoutineTeamIds = [DefaultServerAnswers.ART] });
        Assert.Equal(words, page.Find("#daily-routine-preview p").TextContent);

        page.Pick("daily-routine-teams", 1);
        Assert.NotEmpty(MomentsOf(page));
        foreach (long team in new[] { DefaultServerAnswers.ART, DefaultServerAnswers.CHARACTERS })
            await page.Find($"#daily-routine-teams-remove-{team}").ClickAsync(new MouseEventArgs());

        Assert.Empty(MomentsOf(page));
        Assert.Equal(words, page.Find("#daily-routine-preview p").TextContent);
    }

    private static async Task PickSkipDateAsync(IRenderedComponent<OrganisationSettingsPage> page, DateOnly date)
    {
        await page.Find("#daily-routine-skip-dates").ClickAsync(new MouseEventArgs());
        await page.Find($"[data-date='{date:yyyy-MM-dd}']").ClickAsync(new MouseEventArgs());
    }

    /// <summary>Each moment of the preview's day, as its time and what happens then.</summary>
    private static IReadOnlyList<string> MomentsOf(IRenderedComponent<OrganisationSettingsPage> page) =>
        page.FindAll("#daily-routine-preview li").Select(moment => string.Join('|', moment.Children.Select(part => part.TextContent))).ToList();

    private IReadOnlyList<OrganisationSettingsForm> Sent() => Server.Sent<IOrganisationSettingsService, OrganisationSettingsForm>(service => service.ChangeAsync(default!, default));

    private IRenderedComponent<OrganisationSettingsPage> Open(OrganisationSettings settings)
    {
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), settings);
        return Render<OrganisationSettingsPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN).AddCascadingValue(Calendar));
    }
}
