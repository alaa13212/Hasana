using AngleSharp.Dom;
using Bunit;
using Hasana.Application.DailyChecks;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Slack;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class DailyCheckScreenTests : LocalisedContextBase
{
    private static readonly DailyCheckView DAILY = new(4, "design-daily", new DailyCheckValues(new TimeOnly(13, 0), Language.ENGLISH, DailyCheckValues.FIRST_REASONS), false);
    private static readonly DailyCheckView FAILED = new(5, "sales-daily", new DailyCheckValues(new TimeOnly(9, 30), Language.ARABIC, MentionReason.NoFutureDue | MentionReason.Overdue), true);
    private static readonly DailyCheckSettings ON = new(true, true, [DAILY, FAILED], false);
    private static readonly SlackSettings CONNECTED = new(new ConnectedSlack("Al Noor Studio", null), new SlackManifest("{ \"first\": 1 }", "https://api.slack.com/apps?new_app=1"));

    public DailyCheckScreenTests()
    {
        Server.Answer<ISlackConnectionService, SlackSettings>(service => service.GetSettingsAsync(default), CONNECTED);
        AnswerMissing();
    }

    [Fact]
    public void Nothing_tells_of_Daily_checks_before_Slack_is_connected()
    {
        Server.Answer<ISlackConnectionService, SlackSettings>(service => service.GetSettingsAsync(default), CONNECTED with { Connection = null });

        Assert.Empty(Render<SlackPage>().FindAll("#daily-checks"));
    }

    [Theory]
    [InlineData("en", "Daily checks", "Post daily checks", "The app still lacks: groups:read", "Replace the keys")]
    [InlineData("ar", "المتابعة اليومية", "نشر المتابعة اليومية", "ما زال ينقص التطبيق: groups:read", "استبدال المفاتيح")]
    public async Task Turning_them_on_shows_the_new_manifest_and_what_is_left_to_do_in_Slack(string code, string heading, string toggle, string lacks, string replace)
    {
        UseLanguage(code);
        Server.Answer<IDailyCheckService, DailyCheckSettings>(service => service.TurnAsync(default, default), new DailyCheckSettings(true, true, [], false));
        AnswerMissing(SlackPermissions.PRIVATE_CHANNELS);
        IRenderedComponent<SlackPage> page = Render<SlackPage>();
        Assert.Contains(heading, page.Find("#daily-checks h2").TextContent, StringComparison.Ordinal);
        Assert.Equal(toggle, page.Find("label[for=daily-checks-on]").TextContent.Trim());
        Assert.Empty(page.FindAll("#new-daily-check, #daily-check-steps, #daily-check-list"));
        Server.Answer<ISlackConnectionService, SlackSettings>(service => service.GetSettingsAsync(default), CONNECTED with { Manifest = CONNECTED.Manifest! with { Json = "{ \"second\": 2 }" } });

        await page.Find("#daily-checks-on").ChangeAsync(true);

        Assert.True(Assert.Single(Server.Sent<IDailyCheckService, bool>(service => service.TurnAsync(default, default))));
        Assert.Contains("second", page.Find("#slack-manifest-json").TextContent, StringComparison.Ordinal);
        Assert.Equal(lacks, WordsOf(page.Find("#daily-check-permissions")));
        Assert.Equal(["chat:write", "channels:read", "channels:history", "groups:read", "groups:history", "users:read", "users:read.email"], page.FindAll("#daily-check-steps code").Select(WordsOf));
        Assert.Contains(replace, page.Find("#daily-check-steps").TextContent, StringComparison.Ordinal);
        Assert.Contains("/invite @Hasana", page.Find("#daily-checks-invite").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(page);

        AnswerMissing();
        await page.Find("#daily-check-ask-again").ClickAsync();
        Assert.Empty(page.FindAll("#daily-check-steps"));
        Assert.NotNull(page.Find("#daily-checks-invite"));
    }

    [Theory]
    [InlineData("en", "Slack did not answer. Try again in a moment.")]
    [InlineData("ar", "لم يُجب Slack. حاول مرة أخرى بعد قليل.")]
    public void When_Slack_does_not_say_which_permissions_are_missing_the_page_lists_them_all(string code, string told)
    {
        UseLanguage(code);
        AnswerChecks(ON);
        Server.Refuse<IDailyCheckService, IReadOnlyList<string>>(service => service.FindMissingPermissionsAsync(default), Refusal.SlackUnreachable);

        IRenderedComponent<DailyChecksSection> section = RenderSection();

        Assert.Contains(told, section.Find("#daily-checks").TextContent, StringComparison.Ordinal);
        Assert.NotNull(section.Find("#daily-check-steps"));
        Assert.Empty(section.FindAll("#daily-check-permissions"));
    }

    [Theory]
    [InlineData("en", "design-daily 13:00, in English Mentions people for: No daily update", "sales-daily The last report failed 09:30, in العربية Mentions people for: No future due date, Overdue tasks")]
    [InlineData("ar", "design-daily 13:00، بلغة English يُشار إلى الأشخاص بسبب: لا تحديث يومي", "sales-daily فشل التقرير الأخير 09:30، بلغة العربية يُشار إلى الأشخاص بسبب: لا تاريخ استحقاق قادم، مهام متأخرة")]
    public void Each_check_shows_its_channel_time_language_and_reasons_and_whether_its_last_report_failed(string code, string first, string second)
    {
        UseLanguage(code);
        AnswerChecks(ON);

        IRenderedComponent<DailyChecksSection> section = RenderSection();

        Assert.Equal([first, second], section.FindAll("#daily-check-list > li > .list-col-grow").Select(row => string.Join(' ', row.QuerySelectorAll("bdi, .badge, .text-muted").Select(WordsOf))));
        Assert.Empty(section.FindAll("#daily-checks-slack-off, #daily-checks-kept"));
        AssertFitsAPhone(section);
    }

    [Theory]
    [InlineData("en", DailyCheckProblem.AppNotInChannel, "the app is not in the channel. Write /invite @Hasana there.")]
    [InlineData("en", DailyCheckProblem.PermissionMissing, "the Slack app lacks a permission.")]
    [InlineData("en", DailyCheckProblem.ChannelArchived, "the channel is archived. Unarchive it in Slack")]
    [InlineData("en", DailyCheckProblem.ChannelNotFound, "Slack does not show the app this channel.")]
    [InlineData("en", DailyCheckProblem.PostingRestricted, "only some may post in the channel. Let the app post there")]
    [InlineData("en", DailyCheckProblem.Refused, "Slack refuses what it asks for.")]
    [InlineData("ar", DailyCheckProblem.AppNotInChannel, "التطبيق ليس في القناة.")]
    [InlineData("ar", DailyCheckProblem.PermissionMissing, "تنقص تطبيق Slack صلاحية.")]
    [InlineData("ar", DailyCheckProblem.ChannelArchived, "القناة مؤرشفة. ألغِ أرشفتها في Slack")]
    [InlineData("ar", DailyCheckProblem.ChannelNotFound, "لا يُظهر Slack هذه القناة للتطبيق.")]
    [InlineData("ar", DailyCheckProblem.PostingRestricted, "النشر في القناة مقصور على بعض الأعضاء. اسمح للتطبيق بالنشر")]
    [InlineData("ar", DailyCheckProblem.Refused, "يرفض Slack ما تطلبه.")]
    public async Task A_check_that_cannot_run_says_why_and_what_to_do_until_a_save_finds_it_repaired(string code, DailyCheckProblem problem, string told)
    {
        UseLanguage(code);
        AnswerChecks(ON with { Checks = [DAILY, FAILED with { Problem = problem }] });
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        Assert.Contains(told, section.Find("#daily-check-5-problem").TextContent, StringComparison.Ordinal);
        Assert.Empty(section.FindAll("#daily-check-4-problem, #daily-check-list .badge"));
        AssertFitsAPhone(section);

        DailyCheckSettings repaired = ON with { Checks = [DAILY, FAILED with { DidLastRunFail = false }] };
        Server.Answer<IDailyCheckService, DailyCheckSettings>(service => service.ChangeAsync(default!, default), repaired);
        AnswerChecks(repaired);
        await section.Find("#edit-daily-check-5-open").ClickAsync();
        await section.Find("#edit-daily-check-5-form").SubmitAsync();
        await section.Find("#edit-daily-check-5").TriggerEventAsync("onclose", EventArgs.Empty);

        Assert.Empty(section.FindAll("#daily-check-5-problem, #daily-check-list .badge"));
    }

    [Theory]
    [InlineData("en", "Hasana tries again on each Working day.", "To check now, open these settings with the pencil and save.", "The next report will show whether this is repaired.")]
    [InlineData("ar", "يحاول Hasana من جديد في كل يوم عمل.", "للتحقق الآن، افتح هذه الإعدادات بأيقونة القلم واحفظها.", "سيبيّن التقرير التالي هل أُصلح ذلك.")]
    public void A_check_that_cannot_run_promises_only_what_will_happen(string code, string tries, string save, string next)
    {
        UseLanguage(code);
        Assert.Equal([tries, save], PromisesOf(DailyCheckProblem.ChannelArchived, ON));
        Assert.Equal([tries, next], PromisesOf(DailyCheckProblem.PostingRestricted, ON));
        Assert.Equal([tries, next], PromisesOf(DailyCheckProblem.Refused, ON));
        Assert.Equal([save], PromisesOf(DailyCheckProblem.ChannelArchived, ON with { IsSlackOn = false }));
        Assert.Empty(PromisesOf(DailyCheckProblem.Refused, ON with { IsSlackOn = false }));
        Assert.Empty(PromisesOf(DailyCheckProblem.ChannelArchived, ON with { IsOn = false }));
        Assert.Empty(PromisesOf(DailyCheckProblem.ChannelArchived, ON with { IsSlackRefused = true }));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("nothing missing")]
    [InlineData("off")]
    [InlineData("Slack refuses")]
    public void The_steps_a_missing_permission_points_to_show_once_whatever_the_state(string state)
    {
        AnswerMissing(state == "missing" ? [SlackPermissions.WRITE] : []);
        DailyCheckSettings settings = ON with { IsOn = state != "off", IsSlackRefused = state == "Slack refuses" };

        AnswerChecks(settings with { Checks = [FAILED with { Problem = DailyCheckProblem.PermissionMissing }] });
        Assert.Contains("chat:write", Assert.Single(RenderSection().FindAll("#daily-check-steps")).TextContent, StringComparison.Ordinal);

        AnswerChecks(settings with { Checks = [FAILED with { Problem = DailyCheckProblem.ChannelArchived }] });
        Assert.Equal(state == "missing" ? 1 : 0, RenderSection().FindAll("#daily-check-steps").Count);
    }

    [Theory]
    [InlineData("en", "Slack is not working: it refuses the organisation’s connection")]
    [InlineData("ar", "لا يعمل Slack: فهو يرفض اتصال المنظمة")]
    public void The_settings_say_that_Slack_is_not_working_in_place_of_the_permissions(string code, string told)
    {
        UseLanguage(code);
        AnswerChecks(ON with { IsSlackRefused = true });

        IRenderedComponent<DailyChecksSection> section = RenderSection();

        Assert.StartsWith(told, section.Find("#daily-checks-slack-refused").TextContent, StringComparison.Ordinal);
        Assert.Empty(section.FindAll("#daily-check-permissions, #daily-check-steps"));
        Assert.Empty(Server.CallsTo<IDailyCheckService>(service => service.FindMissingPermissionsAsync(default)));
    }

    [Theory]
    [InlineData("en", "Slack messages are off for everyone")]
    [InlineData("ar", "رسائل Slack متوقفة للجميع")]
    public void The_settings_say_that_no_report_goes_out_while_Slack_messages_are_off(string code, string told)
    {
        UseLanguage(code);
        AnswerChecks(ON with { IsSlackOn = false });

        Assert.StartsWith(told, RenderSection().Find("#daily-checks-slack-off").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Nothing is posted while daily checks are off.")]
    [InlineData("ar", "لا يُنشر شيء ما دامت المتابعة اليومية متوقفة.")]
    public void Checks_kept_while_off_still_show_and_none_can_be_made(string code, string told)
    {
        UseLanguage(code);
        AnswerChecks(ON with { IsOn = false });

        IRenderedComponent<DailyChecksSection> section = RenderSection();

        Assert.StartsWith(told, section.Find("#daily-checks-kept").TextContent, StringComparison.Ordinal);
        Assert.Equal(2, section.FindAll("#daily-check-list > li").Count);
        Assert.Empty(section.FindAll("#new-daily-check, #daily-checks-invite"));
    }

    [Theory]
    [InlineData("en", "App not invited", "Invite the app to this channel", "Choose a channel.")]
    [InlineData("ar", "لم يُدعَ التطبيق", "ادعُ التطبيق إلى هذه القناة", "اختر قناة.")]
    public async Task A_check_is_made_with_a_channel_picked_from_those_Slack_shows(string code, string note, string uninvited, string missing)
    {
        UseLanguage(code);
        AnswerChecks(ON with { Checks = [] });
        Server.Answer<IDailyCheckService, IReadOnlyList<SlackChannel>>(service => service.GetChannelsAsync(default), [new SlackChannel("C1", "design-daily", true), new SlackChannel("C2", "open", false)]);
        Server.Answer<IDailyCheckService, DailyCheckSettings>(service => service.MakeAsync(default!, default), ON with { Checks = [DAILY] });
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        await section.Find("#new-daily-check-open").ClickAsync();
        await section.Find("#new-daily-check-form").SubmitAsync();
        Assert.Contains(missing, section.Find("#new-daily-check-form").TextContent, StringComparison.Ordinal);

        await section.Find("#daily-check-channel").ClickAsync();
        Assert.Contains(note, section.Find("#daily-check-channel-option-1").TextContent, StringComparison.Ordinal);
        await section.Find("#daily-check-channel-option-1").ClickAsync();
        Assert.StartsWith(uninvited, section.Find("#daily-check-channel-uninvited").TextContent, StringComparison.Ordinal);
        await section.Find("#daily-check-time").ChangeAsync("14:15");
        Assert.Equal([true, false, false], section.FindAll("#daily-check-reasons input").Select(input => input.HasAttribute("checked")));
        await section.Find("#daily-check-reasons-NoDailyUpdate").ChangeAsync(false);
        await section.Find("#daily-check-reasons-Overdue").ChangeAsync(true);
        await section.Find("#new-daily-check-form").SubmitAsync();

        NewDailyCheckForm sent = Assert.Single(Server.Sent<IDailyCheckService, NewDailyCheckForm>(service => service.MakeAsync(default!, default)));
        Assert.Equal(("C2", new TimeOnly(14, 15), code, MentionReason.Overdue), (sent.ChannelId, sent.Time, sent.Language!.Code, sent.Reasons));
        Assert.Single(section.FindAll("#daily-check-list > li"));
    }

    [Theory]
    [InlineData("en", "Channel: Choose a channel", "Choose a channel.")]
    [InlineData("ar", "القناة: اختر قناة", "اختر قناة.")]
    public async Task Each_opening_of_the_new_check_dialog_starts_with_no_channel(string code, string none, string missing)
    {
        UseLanguage(code);
        AnswerChecks(ON);
        AnswerChannels(new SlackChannel("C1", "design-daily", true));
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        await section.Find("#new-daily-check-open").ClickAsync();
        await section.Find("#daily-check-channel").ClickAsync();
        await section.Find("#daily-check-channel-option-0").ClickAsync();
        AnswerChannels();

        await section.Find("#new-daily-check-open").ClickAsync();
        Assert.Equal(none, Plain(section.Find("#daily-check-channel").GetAttribute("aria-label")!));
        await section.Find("#new-daily-check-form").SubmitAsync();

        Assert.Contains(missing, section.Find("#new-daily-check-form").TextContent, StringComparison.Ordinal);
        Assert.Empty(Server.CallsTo<IDailyCheckService>(service => service.MakeAsync(default!, default)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_older_answer_about_the_channels_changes_nothing_once_a_later_one_came(bool isRefused)
    {
        AnswerChecks(ON);
        TaskCompletionSource<IReadOnlyList<SlackChannel>> older = Server.HoldNext<IDailyCheckService, IReadOnlyList<SlackChannel>>(service => service.GetChannelsAsync(default));
        AnswerChannels(new SlackChannel("C1", "design-daily", true));
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        Task first = section.Find("#new-daily-check-open").ClickAsync();
        await section.Find("#new-daily-check-open").ClickAsync();

        if (isRefused)
            older.SetException(new RefusedException(Refusal.SlackUnreachable));
        else
            older.SetResult([new SlackChannel("C2", "stale", true)]);
        await first;

        await section.Find("#daily-check-channel").ClickAsync();
        Assert.Contains("design-daily", section.Find("#daily-check-channel-option-0").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_steps_say_nothing_of_pasting_a_token_while_the_page_takes_no_keys()
    {
        AnswerChecks(ON);
        AnswerMissing(SlackPermissions.PEOPLE);
        Server.Answer<ISlackConnectionService, SlackSettings>(service => service.GetSettingsAsync(default), CONNECTED with { Manifest = null });

        IRenderedComponent<SlackPage> page = Render<SlackPage>();

        Assert.Empty(page.FindAll("#slack-keys"));
        Assert.DoesNotContain("Replace the keys", page.Find("#daily-check-steps").TextContent, StringComparison.Ordinal);
        Assert.Equal(2, page.FindAll("#daily-check-steps > li").Count);
    }

    [Theory]
    [InlineData("en", "The Slack app lacks a permission daily checks need.")]
    [InlineData("ar", "ينقص تطبيق Slack صلاحية تحتاج إليها المتابعة اليومية.")]
    public async Task The_new_check_dialog_says_why_there_are_no_channels(string code, string told)
    {
        UseLanguage(code);
        AnswerChecks(ON);
        Server.Refuse<IDailyCheckService, IReadOnlyList<SlackChannel>>(service => service.GetChannelsAsync(default), Refusal.SlackPermissionMissing);
        IRenderedComponent<DailyChecksSection> section = RenderSection();

        await section.Find("#new-daily-check-open").ClickAsync();

        Assert.Contains(told, section.Find("#new-daily-check").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Change the daily check in design-daily", "Someone else changed this daily check meanwhile.", "Enter a time.")]
    [InlineData("ar", "تعديل المتابعة اليومية في design-daily", "عدّل شخص آخر هذه المتابعة اليومية في هذه الأثناء.", "أدخل وقتًا.")]
    public async Task A_change_somebody_else_overtook_is_told_and_the_form_shows_what_they_set(string code, string title, string told, string noTime)
    {
        UseLanguage(code);
        AnswerChecks(ON);
        Server.Refuse<IDailyCheckService, DailyCheckSettings>(service => service.ChangeAsync(default!, default), Refusal.DailyCheckChangedMeanwhile);
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        await section.Find("#edit-daily-check-4-open").ClickAsync();
        Assert.Equal(title, WordsOf(section.Find("#edit-daily-check-4-title")));
        await section.Find("#daily-check-4-time").ChangeAsync(string.Empty);
        Assert.Contains(noTime, section.Find("#edit-daily-check-4-form").TextContent, StringComparison.Ordinal);
        await section.Find("#daily-check-4-time").ChangeAsync("15:00");
        DailyCheckView latest = DAILY with { Values = DAILY.Values with { Time = new TimeOnly(16, 45), Reasons = MentionReason.Overdue } };
        AnswerChecks(ON with { Checks = [latest, FAILED] });

        await section.Find("#edit-daily-check-4-form").SubmitAsync();

        Assert.Contains(told, section.Find("#edit-daily-check-4-form").TextContent, StringComparison.Ordinal);
        Assert.StartsWith("16:45", section.Find("#daily-check-4-time").GetAttribute("value"), StringComparison.Ordinal);
        Assert.Equal([false, false, true], section.FindAll("#daily-check-4-reasons input").Select(input => input.HasAttribute("checked")));
        await section.Find("#daily-check-4-time").ChangeAsync("17:00");
        await section.Find("#edit-daily-check-4-form").SubmitAsync();
        DailyCheckForm sent = Server.Sent<IDailyCheckService, DailyCheckForm>(service => service.ChangeAsync(default!, default))[^1];
        Assert.Equal((latest.Values, new TimeOnly(17, 0)), (sent.Before, sent.Time));
    }

    [Theory]
    [InlineData("en", "Mention people in the report for", "No daily update", "No future due date", "Overdue tasks")]
    [InlineData("ar", "الإشارة إلى الأشخاص في التقرير بسبب", "لا تحديث يومي", "لا تاريخ استحقاق قادم", "مهام متأخرة")]
    public async Task The_reasons_to_mention_people_are_three_switches_named_in_words(string code, string legend, params string[] names)
    {
        UseLanguage(code);
        AnswerChecks(ON);
        Server.Answer<IDailyCheckService, DailyCheckSettings>(service => service.ChangeAsync(default!, default), ON);
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        await section.Find("#edit-daily-check-5-open").ClickAsync();
        Assert.Equal(legend, section.Find("#daily-check-5-reasons legend").TextContent);
        Assert.Equal(names, section.FindAll("#daily-check-5-reasons label").Select(WordsOf));

        await section.Find("#daily-check-5-reasons-NoFutureDue").ChangeAsync(false);
        await section.Find("#edit-daily-check-5-form").SubmitAsync();

        Assert.Equal(MentionReason.Overdue, Assert.Single(Server.Sent<IDailyCheckService, DailyCheckForm>(service => service.ChangeAsync(default!, default))).Reasons);
    }

    [Theory]
    [InlineData("en", "No more reports are posted in design-daily. Those already there stay in Slack.")]
    [InlineData("ar", "لن تُنشر تقارير أخرى في design-daily. ويبقى ما نُشر منها في Slack.")]
    public async Task A_check_is_deleted_once_confirmed(string code, string message)
    {
        UseLanguage(code);
        AnswerChecks(ON);
        Server.Answer<IDailyCheckService, DailyCheckSettings>(service => service.DeleteAsync(default, default), ON with { Checks = [FAILED] });
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        Assert.Contains(message, section.Find("#delete-daily-check-4-dialog").TextContent, StringComparison.Ordinal);
        AnswerChecks(ON with { Checks = [FAILED] });

        await section.Find("#delete-daily-check-4-confirm").ClickAsync();

        Assert.Equal([4], Server.Sent<IDailyCheckService, long>(service => service.DeleteAsync(default, default)));
        Assert.Single(section.FindAll("#daily-check-list > li"));
    }

    [Theory]
    [InlineData("en", "It also deletes every daily check and every choice of who someone in Slack is.", "Only daily checks post in channels.")]
    [InlineData("ar", "ويحذف أيضًا كل متابعة يومية وكل اختيار لمن يكون الأشخاص في Slack.", "ولا يُنشر في القنوات إلا المتابعة اليومية.")]
    public void The_page_says_what_disconnecting_deletes_and_what_is_posted_in_channels(string code, string deleted, string posted)
    {
        UseLanguage(code);

        IRenderedComponent<SlackPage> page = Render<SlackPage>();

        Assert.Contains(deleted, page.Find("#slack-disconnect-dialog").TextContent, StringComparison.Ordinal);
        Assert.Contains(posted, page.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Daily checks", "On", "Daily check in a channel", "design-daily: 13:00, in English", "Mentions nobody", "Person in Slack for daily checks")]
    [InlineData("ar", "المتابعة اليومية", "قيد التشغيل", "متابعة يومية في قناة", "design-daily: 13:00، بلغة English", "لا يُشار إلى أحد", "شخص في Slack للمتابعة اليومية")]
    public void The_change_list_words_what_was_done_to_the_checks(string code, string turned, string on, string made, string check, string mentions, string tied)
    {
        UseLanguage(code);
        SettingChange[] changes =
        [
            new() { Setting = OrganisationSetting.DailyChecks, From = [bool.FalseString], To = [bool.TrueString], ChangedBy = "Huda", ChangedAt = DefaultServerAnswers.POSTED },
            new() { Setting = OrganisationSetting.DailyCheck, From = [], To = ["design-daily", "13:00", "en", "None"], ChangedBy = "Huda", ChangedAt = DefaultServerAnswers.POSTED },
            new() { Setting = OrganisationSetting.SlackTie, From = [], To = ["Mona Al-Saud", "mona.s"], ChangedBy = "Huda", ChangedAt = DefaultServerAnswers.POSTED },
        ];

        string words = WordsOf(Render<SettingChangeList>(parameters => parameters.Add(list => list.Changes, changes)).Find("ol"));

        Assert.All([turned, on, made, check, mentions, tied, "Mona Al-Saud: mona.s"], told => Assert.Contains(told, words, StringComparison.Ordinal));
    }

    [Fact]
    public void The_address_of_a_check_brings_its_row_into_view()
    {
        AnswerChecks(ON);
        Services.GetRequiredService<NavigationManager>().NavigateTo(SlackRoutes.PathOfCheck(FAILED.Id));

        Render<SlackPage>();

        Assert.Equal(["daily-check-5"], ((StubBrowserElements)Services.GetRequiredService<IBrowserElements>()).Shown);
    }

    /// <summary>What the page says will happen, or can be done, about a check with <paramref name="problem" />.</summary>
    private IReadOnlyList<string> PromisesOf(DailyCheckProblem problem, DailyCheckSettings settings)
    {
        AnswerChecks(settings with { Checks = [FAILED with { Problem = problem }] });
        return RenderSection().FindAll("#daily-check-5-problem span").Skip(1).Select(WordsOf).ToList();
    }

    private IRenderedComponent<DailyChecksSection> RenderSection() => Render<DailyChecksSection>(parameters => parameters.Add(section => section.CanReplaceKeys, true));

    /// <summary>The words of <paramref name="element" /> with one space between them and without the marks that isolate names.</summary>
    private static string WordsOf(IElement element) =>
        Plain(string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    private static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal);

    private void AnswerChannels(params IReadOnlyList<SlackChannel> channels) => Server.Answer<IDailyCheckService, IReadOnlyList<SlackChannel>>(service => service.GetChannelsAsync(default), channels);

    private void AnswerChecks(DailyCheckSettings settings) => Server.Answer<IDailyCheckService, DailyCheckSettings>(service => service.GetAsync(default), settings);

    private void AnswerMissing(params IReadOnlyList<string> missing) => Server.Answer<IDailyCheckService, IReadOnlyList<string>>(service => service.FindMissingPermissionsAsync(default), missing);
}
