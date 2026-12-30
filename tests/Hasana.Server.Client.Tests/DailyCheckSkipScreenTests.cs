using Bunit;
using Hasana.Application.DailyChecks;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Setup;
using Hasana.Domain.Calendar;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;
using Hasana.Server.Client.Components;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class DailyCheckSkipScreenTests : DailyCheckContextBase
{
    private const string LEFT_OUT = "#daily-check-4-left-out";
    private const string LEAVE = "#daily-check-4-leave";
    private const string DATES = "#daily-check-4-skip-dates";

    private static readonly ChannelMember HUDA = new("U1", "Huda Karim");
    private static readonly ChannelMember RAMI = new("U2", "rami");
    private static readonly DateOnly TODAY = new(2026, 12, 8);
    private static readonly DailyCheckView DAILY = new(4, "design-daily", new DailyCheckValues(new TimeOnly(13, 0), Language.ENGLISH, DailyCheckValues.FIRST_REASONS) { LeftOut = [RAMI], SkipDates = [new DateOnly(2026, 12, 24)] }, false);

    private readonly WorkingCalendar _calendar = new(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));

    public DailyCheckSkipScreenTests()
    {
        AnswerChecks(SettingsOf(DAILY));
        AnswerMissing();
        Server.Answer<IDailyCheckService, IReadOnlyList<ChannelMember>>(service => service.GetMembersAsync(default, default), [HUDA]);
        Server.Answer<IDailyCheckService, DailyCheckSettings>(service => service.ChangeAsync(default!, default), SettingsOf(DAILY));
    }

    [Theory]
    [InlineData("en", "People left out", "Leave emoji", "Skip dates", "Thu 24 Dec")]
    [InlineData("ar", "المستثنَون", "رموز الإجازة", "أيام بلا تقرير", "الخميس 24 ديسمبر")]
    public async Task The_form_shows_whom_and_when_the_check_skips(string code, string leftOut, string leave, string dates, string date)
    {
        UseLanguage(code);

        IRenderedComponent<DailyChecksSection> section = await OpenAsync();

        string words = section.Find("#edit-daily-check-4-form").TextContent;
        Assert.All([leftOut, leave, dates], label => Assert.Contains(label, words, StringComparison.Ordinal));
        Assert.Equal(["rami"], ChipsOf(section, LEFT_OUT));
        Assert.Equal(["🌴 :palm_tree:", "🤒 :face_with_thermometer:"], ChipsOf(section, LEAVE));
        Assert.Equal([date], ChipsOf(section, DATES));
        Assert.Empty(Server.CallsTo<IDailyCheckService>(service => service.GetMembersAsync(default, default)));
        AssertFitsAPhone(section);
    }

    [Fact]
    public async Task What_is_picked_and_taken_off_is_sent()
    {
        IRenderedComponent<DailyChecksSection> section = await OpenAsync();

        await section.Find(LEFT_OUT).ClickAsync();
        await section.WaitForElement($"{LEFT_OUT}-option-0").ClickAsync();
        await section.Find($"{LEFT_OUT}-remove-U2").ClickAsync();
        await section.Find($"{LEAVE}-remove-palm_tree").ClickAsync();
        await TypeEmojiAsync(section, ":Al-Noor_leave:");
        await PickDateAsync(section, "2026-12-08");
        await section.Find($"{DATES}-remove-2026-12-24").ClickAsync();
        await section.Find("#edit-daily-check-4-form").SubmitAsync();

        DailyCheckForm sent = Assert.Single(Server.Sent<IDailyCheckService, DailyCheckForm>(service => service.ChangeAsync(default!, default)));
        Assert.Equal([HUDA], sent.LeftOut);
        Assert.Equal(["face_with_thermometer", "al-noor_leave"], sent.LeaveEmoji);
        Assert.Equal([TODAY], sent.SkipDates);
        Assert.Equal(DAILY.Values, sent.Before);
    }

    [Fact]
    public async Task Someone_left_out_who_has_left_the_channel_can_be_put_back_after_being_taken_off()
    {
        IRenderedComponent<DailyChecksSection> section = await OpenAsync();
        await section.Find($"{LEFT_OUT}-remove-U2").ClickAsync();
        Assert.Empty(ChipsOf(section, LEFT_OUT));

        await section.Find(LEFT_OUT).ClickAsync();
        section.WaitForElement($"{LEFT_OUT}-option-0");
        Assert.Equal(["Huda Karim", "rami"], section.FindAll($"{LEFT_OUT}-options .picker-option").Select(WordsOf));
        await section.Find($"{LEFT_OUT}-option-1").ClickAsync();
        await section.Find("#edit-daily-check-4-form").SubmitAsync();

        Assert.Equal([RAMI], Assert.Single(Server.Sent<IDailyCheckService, DailyCheckForm>(service => service.ChangeAsync(default!, default))).LeftOut);
    }

    [Fact]
    public async Task A_date_taken_off_can_be_picked_again_at_once()
    {
        IRenderedComponent<DailyChecksSection> section = await OpenAsync();

        await PickDateAsync(section, "2026-12-09");
        Assert.Equal("Add a date", section.Find(DATES).TextContent.Trim());
        await section.Find($"{DATES}-remove-2026-12-09").ClickAsync();
        await PickDateAsync(section, "2026-12-09");

        Assert.Equal(["Wed 9 Dec", "Thu 24 Dec"], ChipsOf(section, DATES));
    }

    [Theory]
    [InlineData("en", "That date has passed.", "Write the emoji’s name as Slack does")]
    [InlineData("ar", "مضى هذا التاريخ.", "اكتب اسم الرمز كما يكتبه Slack")]
    public async Task A_past_date_and_what_no_emoji_is_called_are_not_added_and_the_form_says_why(string code, string passed, string noEmoji)
    {
        UseLanguage(code);
        IRenderedComponent<DailyChecksSection> section = await OpenAsync();

        await PickDateAsync(section, "2026-12-07");
        await TypeEmojiAsync(section, "🌴");

        string words = section.Find("#edit-daily-check-4-form").TextContent;
        Assert.Contains(passed, words, StringComparison.Ordinal);
        Assert.Contains(noEmoji, words, StringComparison.Ordinal);
        Assert.Single(ChipsOf(section, DATES));
        Assert.Equal(2, ChipsOf(section, LEAVE).Count);

        await PickDateAsync(section, "2026-12-09");
        Assert.DoesNotContain(passed, section.Find("#edit-daily-check-4-form").TextContent, StringComparison.Ordinal);
        Assert.Equal(2, ChipsOf(section, DATES).Count);
    }

    [Theory]
    [InlineData("en", "That date has passed.")]
    [InlineData("ar", "مضى هذا التاريخ.")]
    public async Task A_date_the_server_refuses_is_told_at_the_dates(string code, string passed)
    {
        UseLanguage(code);
        Server.Refuse<IDailyCheckService, DailyCheckSettings>(service => service.ChangeAsync(default!, default), Refusal.SkipDatePassed);
        IRenderedComponent<DailyChecksSection> section = await OpenAsync();

        await section.Find("#edit-daily-check-4-form").SubmitAsync();

        Assert.Contains(passed, section.Find($"{DATES}-refusal").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Slack did not answer.")]
    [InlineData("ar", "لم يُجب Slack.")]
    public async Task While_Slack_does_not_tell_the_members_the_picker_says_why_and_those_left_out_stay(string code, string told)
    {
        UseLanguage(code);
        Server.Refuse<IDailyCheckService, IReadOnlyList<ChannelMember>>(service => service.GetMembersAsync(default, default), Refusal.SlackUnreachable);
        IRenderedComponent<DailyChecksSection> section = await OpenAsync();

        await section.Find(LEFT_OUT).ClickAsync();

        Assert.Contains(told, section.WaitForElement($"{LEFT_OUT}-empty").TextContent, StringComparison.Ordinal);
        Assert.Equal(["rami"], ChipsOf(section, LEFT_OUT));
    }

    [Fact]
    public async Task A_change_somebody_else_overtook_shows_the_lists_they_set()
    {
        Server.Refuse<IDailyCheckService, DailyCheckSettings>(service => service.ChangeAsync(default!, default), Refusal.DailyCheckChangedMeanwhile);
        IRenderedComponent<DailyChecksSection> section = await OpenAsync();
        await section.Find($"{LEFT_OUT}-remove-U2").ClickAsync();
        AnswerChecks(SettingsOf(DAILY with { Values = DAILY.Values with { LeftOut = [HUDA], LeaveEmoji = [], SkipDates = [TODAY] } }));

        await section.Find("#edit-daily-check-4-form").SubmitAsync();

        Assert.Equal(["Huda Karim"], ChipsOf(section, LEFT_OUT));
        Assert.Empty(ChipsOf(section, LEAVE));
        Assert.Single(ChipsOf(section, DATES));
    }

    [Theory]
    [InlineData("en", "People left out of a daily check", "design-daily: None", "design-daily: Huda Karim, rami", "design-daily: :palm_tree:", "design-daily: 24 Dec 2026")]
    [InlineData("ar", "المستثنَون من متابعة يومية", "design-daily: لا شيء", "design-daily: Huda Karim، rami", "design-daily: :palm_tree:", "design-daily: 24 ديسمبر 2026")]
    public void The_change_list_words_what_was_done_to_the_lists(string code, string setting, string none, string people, string emoji, string date)
    {
        UseLanguage(code);
        SettingChange[] changes =
        [
            Change(OrganisationSetting.DailyCheckLeftOut, "Huda Karim", "rami"),
            Change(OrganisationSetting.DailyCheckLeaveEmoji, "palm_tree"),
            Change(OrganisationSetting.DailyCheckSkipDates, "2026-12-24"),
        ];

        string words = WordsOf(Render<SettingChangeList>(parameters => parameters.Add(list => list.Changes, changes)).Find("ol"));

        Assert.All([setting, none, people, emoji, date], told => Assert.Contains(told, words, StringComparison.Ordinal));
    }

    private static DailyCheckSettings SettingsOf(DailyCheckView check) => new(true, true, [check], false);

    private static SettingChange Change(OrganisationSetting setting, params string[] items) =>
        new() { Setting = setting, From = ["design-daily"], To = ["design-daily", .. items], ChangedBy = "Huda", ChangedAt = DefaultServerAnswers.POSTED };

    private static IReadOnlyList<string> ChipsOf(IRenderedComponent<DailyChecksSection> section, string id) => section.FindAll($"{id}-picked > li").Select(WordsOf).ToList();

    private static async Task TypeEmojiAsync(IRenderedComponent<DailyChecksSection> section, string name)
    {
        await section.Find(LEAVE).ClickAsync();
        await section.WaitForElement($"{LEAVE}-search").InputAsync(name);
        await section.WaitForElement($"{LEAVE}-new").ClickAsync();
        await section.Find(LEAVE).ClickAsync();
    }

    private static async Task PickDateAsync(IRenderedComponent<DailyChecksSection> section, string date)
    {
        await section.Find(DATES).ClickAsync();
        await section.WaitForElement($"[data-date='{date}']").ClickAsync();
    }

    private async Task<IRenderedComponent<DailyChecksSection>> OpenAsync()
    {
        IRenderedComponent<DailyChecksSection> section = Render<DailyChecksSection>(parameters => parameters.Add(shown => shown.CanReplaceKeys, true).AddCascadingValue(_calendar));
        await section.WaitForElement("#edit-daily-check-4-open").ClickAsync();
        return section;
    }
}
