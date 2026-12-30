using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Branding;
using Hasana.Application.Capacity;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class OrganisationSettingsPageTests : LocalisedContextBase
{
    private static readonly SignedInPerson MEMBER = new(2, "Sara Al-Qahtani", false, HasLetterShortcuts: true);

    private static readonly DateTimeOffset NINE_UTC = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    private static readonly OrganisationSettings SETTINGS = new()
    {
        TimeZone = "Asia/Riyadh",
        WorkWeek = SetupForm.DEFAULT_WORK_WEEK,
        MemberCapacity = 6,
        BacklogCompletionWindowDays = 14,
        DueDateReasonPresets = ["Scope changed", "Waiting on another team"],
        AttachmentSizeLimitMegabytes = 25,
        UploadCeilingMegabytes = 40,
    };

    public OrganisationSettingsPageTests()
    {
        FakeTimeProvider browserClock = new();
        browserClock.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Asia/Riyadh"));
        Services.AddSingleton<TimeProvider>(browserClock);
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), SETTINGS);
    }

    [Theory]
    [InlineData("en", "Organisation settings", "Member capacity", "Due date reasons", "Other", "At most 40 MB, this install's upload ceiling.")]
    [InlineData("ar", "إعدادات المنظمة", "سعة العضو", "أسباب تغيير تاريخ الاستحقاق", "أخرى", "40 ميغابايت على الأكثر، وهو الحد الأقصى للرفع في هذا التثبيت.")]
    public void The_page_speaks_its_language(string code, string title, string capacity, string reasons, string other, string ceilingHint)
    {
        UseLanguage(code);

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal(capacity, page.Find("label[for=member-capacity]").TextContent);
        Assert.Equal(reasons, page.Find("fieldset:has(#due-date-reasons-fixed) legend").TextContent);
        Assert.StartsWith(other, page.Find("#due-date-reasons-fixed").TextContent.Trim());
        Assert.Equal(ceilingHint, page.Find("#attachment-size-limit-hint").TextContent);
    }

    [Fact]
    public void The_form_starts_from_the_settings_as_they_stand()
    {
        UseLanguage("en");

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.Equal("6", page.Find("#member-capacity").GetAttribute("value"));
        Assert.Equal("14", page.Find("#backlog-completion-window").GetAttribute("value"));
        Assert.Equal(["Scope changed", "Waiting on another team"], Presets(page));
        Assert.Equal("25", page.Find("#attachment-size-limit").GetAttribute("value"));
    }

    [Fact]
    public void Saving_sends_the_settings_and_shows_the_change_list_again()
    {
        UseLanguage("en");
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
            [new SettingChange { Setting = OrganisationSetting.MemberCapacity, From = ["6"], To = ["8"], ChangedBy = "Huda", ChangedAt = NINE_UTC }]);

        page.Find("#member-capacity").Change("8");
        page.Find("#backlog-completion-window").Change("30");
        page.Find("#attachment-size-limit").Change("40");
        page.Find("form").Submit();

        OrganisationSettingsForm sent = Assert.Single(Server.Sent<IOrganisationSettingsService, OrganisationSettingsForm>(service => service.ChangeAsync(default!, default)));
        Assert.Equal((8, 30, 40), (sent.MemberCapacity, sent.BacklogCompletionWindowDays, sent.AttachmentSizeLimitMegabytes));
        Assert.Equal("Changes saved.", page.Find("[role=status]").TextContent);
        Assert.Single(page.FindAll("#change-list ol > li"));
    }

    [Fact]
    public void Requiring_authenticator_codes_is_a_switch_the_form_sends()
    {
        UseLanguage("en");
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        Assert.False(page.Find("#authenticator-code-required").HasAttribute("checked"));
        Assert.Equal("Require authenticator codes", page.Find("label[for=authenticator-code-required]").TextContent.Trim());

        page.Find("#authenticator-code-required").Change(true);
        page.Find("form").Submit();

        Assert.True(Assert.Single(Server.Sent<IOrganisationSettingsService, OrganisationSettingsForm>(service => service.ChangeAsync(default!, default))).IsAuthenticatorCodeRequired);
    }

    [Theory]
    [InlineData("en", "3 people have no authenticator code. Turning this on holds them back at once, until each adds one.", "Add your own authenticator code before you require them. Add yours")]
    [InlineData("ar", "3 أشخاص ليس لديهم رمز مصادقة. تفعيل هذا الخيار يوقفهم فورًا إلى أن يضيف كل منهم رمزًا.", "أضف رمز المصادقة الخاص بك قبل أن تشترط الرموز. أضف رمزك")]
    public void Beside_the_requirement_stands_whom_it_holds_back_and_an_admin_without_a_code_adds_theirs_first(string code, string held, string own)
    {
        UseLanguage(code);
        AnswerMissing(new MissingAuthenticatorCodes(3, IsOwnMissing: true));

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.Equal(held, page.Find("#held-back-count").TextContent);
        Assert.Equal(own, page.Find("#own-code-missing").TextContent);
        Assert.Equal(AuthenticatorCodePage.ROUTE, page.Find("#own-code-missing a").GetAttribute("href"));
        Assert.True(page.Find("#authenticator-code-required").HasAttribute("disabled"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Codes_that_are_required_already_can_be_lifted_and_count_nobody()
    {
        UseLanguage("en");
        AnswerMissing(new MissingAuthenticatorCodes(3, IsOwnMissing: true));
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), SETTINGS with { IsAuthenticatorCodeRequired = true });

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.False(page.Find("#authenticator-code-required").HasAttribute("disabled"));
        Assert.Empty(page.FindAll("#held-back-count, #own-code-missing"));
    }

    [Theory]
    [InlineData("en", "Push messages", "Reminder hour")]
    [InlineData("ar", "الإشعارات الفورية", "ساعة التذكير")]
    public void Push_for_everyone_and_the_Reminder_hour_are_settings_the_form_sends(string code, string push, string hour)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        Assert.Equal((push, hour), (page.Find("label[for=push-on]").TextContent.Trim(), page.Find("label:has(#reminder-hour) > .label").TextContent));
        Assert.True(page.Find("#push-on").HasAttribute("checked"));
        Assert.Equal((24, "8", "08:00"), (page.FindAll("#reminder-hour option").Count, page.Find("#reminder-hour").GetAttribute("value"), page.FindAll("#reminder-hour option")[8].TextContent));

        page.Find("#push-on").Change(false);
        page.Find("#reminder-hour").Change("10");
        page.Find("form").Submit();

        OrganisationSettingsForm sent = Assert.Single(Server.Sent<IOrganisationSettingsService, OrganisationSettingsForm>(service => service.ChangeAsync(default!, default)));
        Assert.Equal((false, 10), (sent.IsPushOn, sent.ReminderHour));
    }

    [Theory]
    [InlineData("en", "Figures about named people", "On", "Off")]
    [InlineData("ar", "أرقام الأشخاص بأسمائهم", "قيد التشغيل", "متوقف")]
    public void Figures_about_named_people_are_a_switch_the_form_sends_and_the_change_list_shows(string code, string setting, string before, string after)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
            [new SettingChange { Setting = OrganisationSetting.NamedFigures, From = ["True"], To = ["False"], ChangedBy = "Huda", ChangedAt = NINE_UTC }]);
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        Assert.Equal(setting, page.Find("label[for=named-figures]").TextContent.Trim());
        Assert.True(page.Find("#named-figures").HasAttribute("checked"));
        Assert.Equal([setting, before, after], page.FindAll("#change-list li p, #change-list li dd").Take(3).Select(part => part.TextContent));

        page.Find("#named-figures").Change(false);
        page.Find("form").Submit();

        Assert.False(Assert.Single(Server.Sent<IOrganisationSettingsService, OrganisationSettingsForm>(service => service.ChangeAsync(default!, default))).HasNamedFigures);
    }

    [Theory]
    [InlineData("en", 1, "One form becomes open to anyone with its link when you save.")]
    [InlineData("en", 3, "3 forms become open to anyone with their link when you save.")]
    [InlineData("ar", 2, "يصبح نموذجان مفتوحين لكل من لديه رابطهما عند الحفظ.")]
    [InlineData("ar", 3, "تصبح 3 نماذج مفتوحة لكل من لديه رابطها عند الحفظ.")]
    public void Allowing_public_forms_again_first_shows_how_many_become_public(string code, int count, string told)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, int>(service => service.CountFormsOpenToAnyoneAsync(default), count);
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        Assert.False(page.Find("#public-forms").HasAttribute("checked"));
        Assert.Empty(page.FindAll("#public-forms-count"));

        page.Find("#public-forms").Change(true);

        Assert.Equal(told, page.Find("#public-forms-count").TextContent);
        page.Find("form").Submit();
        Assert.True(Assert.Single(Server.Sent<IOrganisationSettingsService, OrganisationSettingsForm>(service => service.ChangeAsync(default!, default))).CanOpenFormsToAnyone);
        Assert.Empty(page.FindAll("#public-forms-count"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Forms open to anyone", "Off", "On")]
    [InlineData("ar", "النماذج المفتوحة للجميع", "متوقف", "قيد التشغيل")]
    public void The_change_list_shows_public_forms_as_a_switch(string code, string name, string before, string after)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
            [new SettingChange { Setting = OrganisationSetting.PublicForms, From = ["False"], To = ["True"], ChangedBy = "Huda", ChangedAt = NINE_UTC }]);

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.Contains(name, page.Find("#change-list ol").TextContent);
        Assert.Equal([before, after], page.FindAll("#change-list ol dd").Select(value => value.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "Push messages", "On", "Off")]
    [InlineData("ar", "الإشعارات الفورية", "قيد التشغيل", "متوقف")]
    public void The_change_list_shows_push_as_a_switch_and_the_Reminder_hour_as_a_time(string code, string push, string before, string after)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
        [
            new SettingChange { Setting = OrganisationSetting.PushMessages, From = ["True"], To = ["False"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
            new SettingChange { Setting = OrganisationSetting.ReminderHour, From = ["8"], To = ["10"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
        ]);

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        IReadOnlyList<IElement> changes = page.FindAll("#change-list ol > li");
        Assert.Equal(push, changes[0].QuerySelector("p")!.TextContent);
        Assert.Equal([before, after, "08:00", "10:00"], changes.SelectMany(change => change.QuerySelectorAll("dd")).Select(value => value.TextContent));
    }

    [Theory]
    [InlineData("en", "Require authenticator codes", "Off", "On")]
    [InlineData("ar", "طلب رموز المصادقة", "متوقف", "قيد التشغيل")]
    public void The_change_list_says_whether_authenticator_codes_went_from_off_to_on(string code, string setting, string before, string after)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
        [
            new SettingChange
            {
                Setting = OrganisationSetting.AuthenticatorCodeRequirement,
                From = ["False"],
                To = ["True"],
                ChangedBy = "Huda",
                ChangedAt = NINE_UTC,
            },
        ]);

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        IElement change = page.Find("#change-list ol > li");
        Assert.Equal(setting, change.QuerySelector("p")!.TextContent);
        Assert.Equal([before, after], change.QuerySelectorAll("dd").Select(value => value.TextContent));
    }

    [Theory]
    [InlineData("en", "Start of the goal year", "January", "April")]
    [InlineData("ar", "بداية سنة الأهداف", "يناير", "أبريل")]
    public void The_month_a_goal_year_starts_is_picked_by_name_and_told_by_name_in_the_change_list(string code, string setting, string first, string fourth)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
            [new SettingChange { Setting = OrganisationSetting.GoalYearStart, From = ["1"], To = ["4"], ChangedBy = "Huda", ChangedAt = NINE_UTC }]);
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.Equal(12, page.FindAll("#goal-year-start option").Count);
        Assert.Equal(first, page.FindAll("#goal-year-start option")[0].TextContent);
        page.Find("#goal-year-start").Change("3");
        page.Find("form").Submit();

        Assert.Equal(4, Assert.Single(Server.Sent<IOrganisationSettingsService, OrganisationSettingsForm>(service => service.ChangeAsync(default!, default))).GoalYearStartMonth);
        IElement change = page.Find("#change-list ol > li");
        Assert.Equal(setting, change.QuerySelector("p")!.TextContent);
        Assert.Equal([first, fourth], change.QuerySelectorAll("dd").Select(value => value.TextContent));
    }

    [Fact]
    public void Presets_are_added_renamed_reordered_and_removed_while_Other_stays_last()
    {
        UseLanguage("en");
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        page.Find("#due-date-reasons-add").Click();
        page.Find("#due-date-reasons-2").Change("Priorities changed");
        page.Find("#due-date-reasons-0").Change("Scope grew");
        page.Find("#due-date-reasons-2-handle").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        page.Find("#due-date-reasons-1-remove").Click();
        page.Find("#due-date-reasons-0-handle").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        Assert.Equal(["Waiting on another team", "Scope grew"], Presets(page));
        IElement last = page.FindAll("fieldset ol > li").Last();
        Assert.Equal("due-date-reasons-fixed", last.Id);
        Assert.Empty(last.QuerySelectorAll("input, button"));
        page.Find("form").Submit();
        Assert.Equal(["Waiting on another team", "Scope grew"], Assert.Single(Server.Sent<IOrganisationSettingsService, OrganisationSettingsForm>(service => service.ChangeAsync(default!, default))).DueDateReasonPresets);
    }

    [Fact]
    public async Task A_preset_is_dragged_to_another_place()
    {
        UseLanguage("en");
        StubBrowserDragging dragging = new();
        Services.AddSingleton<IBrowserDragging>(dragging);
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        string?[] before = Presets(page).ToArray();

        await page.InvokeAsync(() => dragging.DropAsync(new ItemDrop(1, null, 1)));

        Assert.Equal([before[1], before[0]], Presets(page));
    }

    [Fact]
    public async Task The_note_that_changes_were_saved_goes_as_a_preset_is_dragged()
    {
        UseLanguage("en");
        StubBrowserDragging dragging = new();
        Services.AddSingleton<IBrowserDragging>(dragging);
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        await page.Find("form").SubmitAsync();
        Assert.Single(page.FindAll("#settings-saved"));

        await page.InvokeAsync(() => dragging.DropAsync(new ItemDrop(1, null, 1)));

        Assert.Empty(page.FindAll("#settings-saved"));
    }

    [Fact]
    public void Presets_move_by_their_handles_and_no_further_than_the_ends_of_the_list()
    {
        UseLanguage("en");
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        string?[] before = Presets(page).ToArray();

        page.Find("#due-date-reasons-0-handle").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        page.Find("#due-date-reasons-1-handle").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        Assert.Equal(before, Presets(page));
        Assert.Empty(page.FindAll("#due-date-reasons-0-up, #due-date-reasons-0-down"));
    }

    [Theory]
    [InlineData("en", "Use a whole number of open tasks, at least 1.")]
    [InlineData("ar", "استخدم عددًا صحيحًا من المهام المفتوحة، 1 على الأقل.")]
    public void A_member_capacity_under_1_is_refused_before_anything_is_sent(string code, string refusal)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        page.Find("#member-capacity").Change("0");
        page.Find("form").Submit();

        Assert.Empty(Server.CallsTo<IOrganisationSettingsService>(service => service.ChangeAsync(default!, default)));
        Assert.Equal(refusal, page.Find("#member-capacity-refusal").TextContent);
    }

    [Fact]
    public void Two_presets_named_alike_are_refused_before_anything_is_sent()
    {
        UseLanguage("en");
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        page.Find("#due-date-reasons-1").Change("scope changed");
        page.Find("form").Submit();

        Assert.Empty(Server.CallsTo<IOrganisationSettingsService>(service => service.ChangeAsync(default!, default)));
        Assert.Equal("Give each reason a different name.", page.Find("#due-date-reasons-refusal").TextContent);
    }

    [Fact]
    public void A_limit_over_the_upload_ceiling_refused_by_the_server_shows_beside_its_answer()
    {
        UseLanguage("en");
        Server.Refuse<IOrganisationSettingsService>(service => service.ChangeAsync(default!, default), Refusal.InvalidAttachmentSizeLimit);
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        page.Find("#attachment-size-limit").Change("41");
        page.Find("form").Submit();

        Assert.Equal("Use a whole number of megabytes from 1 up to this install's upload ceiling.", page.Find("#attachment-size-limit-refusal").TextContent);
        Assert.Empty(page.FindAll("[role=status]"));
    }

    [Theory]
    [InlineData("en", "Only a workspace admin can do this.")]
    [InlineData("ar", "لا يستطيع ذلك إلا مسؤول مساحة العمل.")]
    public void A_member_who_is_not_a_workspace_admin_gets_the_plain_reason_and_no_form(string code, string reason)
    {
        UseLanguage(code);

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(MEMBER);

        Assert.Equal(reason, page.Find("h1 + p").TextContent);
        Assert.Empty(page.FindAll("form"));
    }

    [Theory]
    [InlineData("en", "Member capacity", "From", "6 open tasks", "8 open tasks", "8 Dec 2026")]
    [InlineData("ar", "سعة العضو", "من", "المهام المفتوحة: 6", "المهام المفتوحة: 8", "2026")]
    public void The_change_list_says_who_changed_what_from_what_to_what_and_when(
        string code, string setting, string from, string before, string after, string date)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
            [new SettingChange { Setting = OrganisationSetting.MemberCapacity, From = ["6"], To = ["8"], ChangedBy = "هدى الحربي", ChangedAt = NINE_UTC }]);

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        IElement change = page.Find("#change-list ol > li");
        Assert.Equal(setting, change.QuerySelector("p")!.TextContent);
        Assert.Equal([from, before], change.QuerySelectorAll("dt, dd").Take(2).Select(cell => cell.TextContent));
        Assert.Equal(after, change.QuerySelectorAll("dd")[1].TextContent);
        Assert.Equal("هدى الحربي", change.QuerySelector("bdi[dir=auto]")!.TextContent);
        IElement time = change.QuerySelector("time")!;
        Assert.Contains(date, time.TextContent);
        Assert.Contains("12", time.TextContent);
        Assert.Equal("2026-12-08T09:00:00.0000000+00:00", time.GetAttribute("datetime"));
    }

    [Fact]
    public void Preset_changes_list_each_name_as_it_was_typed()
    {
        UseLanguage("en");
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
        [
            new SettingChange
            {
                Setting = OrganisationSetting.DueDateReasonPresets,
                From = [],
                To = ["تغير النطاق", "Waiting"],
                ChangedBy = "Huda",
                ChangedAt = NINE_UTC,
            },
        ]);

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        IElement[] values = page.FindAll("#change-list ol dd").ToArray();
        Assert.Equal("None", values[0].TextContent.Trim());
        Assert.Equal(["تغير النطاق", "Waiting"], values[1].QuerySelectorAll(".badge bdi[dir=auto]").Select(name => name.TextContent));
    }

    [Fact]
    public void Team_source_and_group_mapping_changes_are_written_in_words()
    {
        UseLanguage("en");
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
        [
            new SettingChange { Setting = OrganisationSetting.TeamSource, From = ["Hasana"], To = ["ProviderGroups"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
            new SettingChange { Setting = OrganisationSetting.GroupMapping, From = [], To = ["art-staff", "Member", "Art"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
            new SettingChange { Setting = OrganisationSetting.GroupMapping, From = ["admins", "WorkspaceAdmin"], To = [], ChangedBy = "Huda", ChangedAt = NINE_UTC },
        ]);

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.Equal(
            ["Team source", "Group mapping", "Group mapping"],
            page.FindAll("#change-list ol li > p.font-medium").Select(name => name.TextContent));
        Assert.Equal(
            ["Managed in Hasana", "Provider's groups", "No mapping", "art-staff → Member in Art", "admins → Workspace admin", "No mapping"],
            page.FindAll("#change-list ol dd").Select(value => value.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "Team", "Art: In use", "Art: Retired", "Art: Deleted")]
    [InlineData("ar", "الفريق", "Art: قيد الاستخدام", "Art: موقوف", "Art: محذوف")]
    public void Teams_retired_and_deleted_are_written_in_words(string code, string name, string inUse, string retired, string deleted)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
        [
            new SettingChange { Setting = OrganisationSetting.TeamStanding, From = ["Art", "Retired"], To = ["Art", "Deleted"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
            new SettingChange { Setting = OrganisationSetting.TeamStanding, From = ["Art", "InUse"], To = ["Art", "Retired"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
        ]);

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.Equal([name, name], page.FindAll("#change-list ol li > p.font-medium").Select(item => item.TextContent));
        Assert.Equal([retired, deleted, inUse, retired], page.FindAll("#change-list ol dd").Select(value => value.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "Workspace admin", "Omar: Not a workspace admin", "Omar: Workspace admin", "Password reset link", "Omar: No link copied", "Omar: Link copied")]
    [InlineData("ar", "مسؤول مساحة العمل", "Omar: ليس مسؤولًا لمساحة العمل", "Omar: مسؤول مساحة العمل", "رابط إعادة تعيين كلمة المرور", "Omar: لم يُنسخ رابط", "Omar: نُسخ رابط")]
    public void What_admins_do_to_someones_access_is_written_in_words(string code, params string[] words)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
        [
            new SettingChange { Setting = OrganisationSetting.WorkspaceAdmin, From = ["Omar", "NotWorkspaceAdmin"], To = ["Omar", "WorkspaceAdmin"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
            new SettingChange { Setting = OrganisationSetting.PasswordResetLink, From = ["Omar", "NoResetLink"], To = ["Omar", "ResetLinkCopied"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
        ]);

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.Equal([words[0], words[3]], page.FindAll("#change-list ol li > p.font-medium").Select(item => item.TextContent));
        Assert.Equal([words[1], words[2], words[4], words[5]], page.FindAll("#change-list ol dd").Select(value => value.TextContent.Trim()));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Issuer address: https://login.alnoor.example", "Client ID: hasana", "Allowed email domains: alnoor.example", "Entered again", "Off")]
    [InlineData("ar", "عنوان المُصدِر: https://login.alnoor.example", "معرّف العميل: hasana", "نطاقات البريد المسموح بها: alnoor.example", "أُدخل من جديد", "متوقف")]
    public void The_sign_in_provider_and_password_sign_in_are_written_in_words(string code, params string[] words)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
        [
            new SettingChange { Setting = OrganisationSetting.SignInProvider, From = [], To = ["https://login.alnoor.example", "hasana", "alnoor.example"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
            new SettingChange { Setting = OrganisationSetting.SignInProviderSecret, From = ["Set"], To = ["Replaced"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
            new SettingChange { Setting = OrganisationSetting.PasswordSignIn, From = ["True"], To = ["False"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
        ]);

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        IReadOnlyList<AngleSharp.Dom.IElement> values = page.FindAll("#change-list ol dd");
        Assert.Equal(words[..3], values[1].QuerySelectorAll("span > span").Select(part => part.TextContent.Trim()));
        Assert.Equal([words[3], words[4]], [values[3].TextContent.Trim(), values[5].TextContent.Trim()]);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Time zone", "Work week", "Workspace default language", "moves no dates")]
    [InlineData("ar", "المنطقة الزمنية", "أسبوع العمل", "اللغة الافتراضية لمساحة العمل", "لا ينقل أي تاريخ")]
    public void Time_zone_work_week_and_default_language_start_as_they_stand_and_are_sent(string code, string timeZone, string workWeek, string language, string hint)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        Assert.Equal(timeZone, page.Find("label[for=time-zone]").TextContent.Trim());
        Assert.Equal([workWeek, language], page.FindAll("fieldset legend").Take(2).Select(legend => legend.TextContent.Trim()));
        Assert.Contains(hint, page.Find("form").TextContent);
        Assert.Equal("Asia/Riyadh", page.Find("#time-zone").GetAttribute("value"));
        Assert.True(page.Find("#work-week-Sunday").HasAttribute("checked"));
        Assert.False(page.Find("#work-week-Friday").HasAttribute("checked"));

        page.Find("#time-zone").Change("Europe/London");
        page.Find("#work-week-Sunday").Change(false);
        page.Find("#default-language").Change("1");
        page.Find("form").Submit();

        OrganisationSettingsForm sent = SentForm();
        Assert.Equal(("Europe/London", Language.ARABIC), (sent.TimeZone, sent.DefaultLanguage));
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday], sent.WorkWeek);
        Assert.Equal("Asia/Riyadh", sent.Before.TimeZone);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Sunday, Monday", "Weekly capacity default", "Task count: 6", "Task count: 9", "Story points: None", "Story points: 12.5")]
    [InlineData("ar", "الأحد، الاثنين", "السعة الأسبوعية الافتراضية", "عدد المهام: 6", "عدد المهام: 9", "Story points: لا شيء", "Story points: 12.5")]
    public void The_change_list_writes_the_calendar_the_language_and_Weekly_capacity_in_words(string code, string days, string capacity, params string[] capacities)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
        [
            new SettingChange { Setting = OrganisationSetting.TimeZone, From = ["Asia/Riyadh"], To = ["Europe/London"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
            new SettingChange { Setting = OrganisationSetting.WorkWeek, From = ["Sunday", "Monday"], To = ["Monday"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
            new SettingChange { Setting = OrganisationSetting.DefaultLanguage, From = ["en"], To = ["ar"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
            new SettingChange { Setting = OrganisationSetting.WeeklyCapacity, From = ["", "6"], To = ["", "9.0"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
            new SettingChange { Setting = OrganisationSetting.WeeklyCapacity, From = ["Story points"], To = ["Story points", "12.5"], ChangedBy = "Huda", ChangedAt = NINE_UTC },
        ]);

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        string[] values = page.FindAll("#change-list ol dd").Select(value => value.TextContent.Trim()).ToArray();
        Assert.Equal(["Asia/Riyadh", "Europe/London", days], values[..3]);
        Assert.Equal(["English", "العربية"], values[4..6]);
        Assert.Equal(capacities, values[6..]);
        Assert.Equal(capacity, page.FindAll("#change-list ol li > p.font-medium").Last().TextContent);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_changed_Weekly_capacity_default_shows_in_the_change_list_at_once()
    {
        UseLanguage("en");
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        page.Find("#member-capacity").Change("8");
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
            [new SettingChange { Setting = OrganisationSetting.WeeklyCapacity, From = ["", "6"], To = ["", "9"], ChangedBy = "Huda", ChangedAt = NINE_UTC }]);

        page.Find("#weekly-capacity-defaults-0-value").Change("9");

        page.WaitForAssertion(() => Assert.Contains("Task count: 9", page.Find("#change-list ol").TextContent));
        Assert.Equal("8", page.Find("#member-capacity").GetAttribute("value"));
    }

    [Theory]
    [InlineData("#member-capacity", "8")]
    [InlineData("#member-capacity", "0")]
    [InlineData("#push-on", false)]
    [InlineData("#reminder-hour", "10")]
    public void The_note_that_changes_were_saved_goes_as_an_answer_changes(string field, object value)
    {
        UseLanguage("en");
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        page.Find("form").Submit();
        Assert.Equal("Changes saved.", page.Find("#settings-saved").TextContent);

        page.Find(field).Change(value);

        Assert.Empty(page.FindAll("#settings-saved"));
        page.Find("form").Submit();
        Assert.Equal(value is "0", page.FindAll("#settings-saved").Count == 0);
    }

    [Fact]
    public void The_note_that_changes_were_saved_goes_with_typing_and_with_a_new_reason()
    {
        UseLanguage("en");
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        page.Find("form").Submit();
        page.Find("form").Input("x");
        Assert.Empty(page.FindAll("#settings-saved"));

        page.Find("form").Submit();
        Assert.Single(page.FindAll("#settings-saved"));
        page.Find("#due-date-reasons-add").Click();
        Assert.Empty(page.FindAll("#settings-saved, #due-date-reasons-refusal"));
    }

    [Theory]
    [InlineData("en", "Nothing was saved: someone else changed a setting you changed too.")]
    [InlineData("ar", "لم يُحفظ شيء: غيّر شخص آخر إعدادًا غيّرته أنت أيضًا.")]
    public void A_save_refused_because_a_setting_changed_meanwhile_shows_its_new_value_and_keeps_the_other_edits(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        Server.Refuse<IOrganisationSettingsService>(service => service.ChangeAsync(default!, default), Refusal.OrganisationSettingChangedMeanwhile);
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), SETTINGS with { MemberCapacity = 7, BacklogCompletionWindowDays = 45 });

        page.Find("#member-capacity").Change("8");
        page.Find("#reminder-hour").Change("10");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("7", page.Find("#member-capacity").GetAttribute("value")));
        Assert.Equal(("45", "10"), (page.Find("#backlog-completion-window").GetAttribute("value"), page.Find("#reminder-hour").GetAttribute("value")));
        Assert.Contains(words, page.Find("form").TextContent);
        Assert.Empty(page.FindAll("#settings-saved"));
        Server.Answer<IOrganisationSettingsService>(service => service.ChangeAsync(default!, default));
        page.Find("form").Submit();
        OrganisationSettingsForm sent = Server.Sent<IOrganisationSettingsService, OrganisationSettingsForm>(service => service.ChangeAsync(default!, default)).Last();
        Assert.Equal((7, 7, 8, 10), (sent.Before.MemberCapacity, sent.MemberCapacity, sent.Before.ReminderHour, sent.ReminderHour));
    }

    [Fact]
    public void After_a_save_the_page_shows_what_others_changed_and_the_next_save_starts_from_there()
    {
        UseLanguage("en");
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), SETTINGS with { ReminderHour = 10, BacklogCompletionWindowDays = 45 });

        page.Find("#reminder-hour").Change("10");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("45", page.Find("#backlog-completion-window").GetAttribute("value")));
        Assert.Single(page.FindAll("#settings-saved"));
        page.Find("form").Submit();
        OrganisationSettingsForm next = Server.Sent<IOrganisationSettingsService, OrganisationSettingsForm>(service => service.ChangeAsync(default!, default)).Last();
        Assert.Empty(next.ToEdit().Changed);
    }

    [Theory]
    [InlineData("en", "Only a workspace admin can do this.")]
    [InlineData("ar", "لا يستطيع ذلك إلا مسؤول مساحة العمل.")]
    public void Someone_who_just_lost_the_role_gets_the_plain_reason_alone(string code, string reason)
    {
        UseLanguage(code);
        LoseTheRole();

        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);

        page.WaitForAssertion(() => Assert.Equal(reason, page.Find("h1 + p").TextContent));
        Assert.Empty(page.FindAll(".loading, form, [role=alert]"));
    }

    [Theory]
    [InlineData("form")]
    [InlineData("#branding-form")]
    [InlineData("#weekly-capacity-defaults-0-value")]
    public void A_role_lost_while_the_page_is_open_is_taken_over_by_whatever_is_sent_next(string sent)
    {
        UseLanguage("en");
        Server.Answer<IOrganisationBrandingService, OrganisationBranding>(service => service.GetAsync(default), new OrganisationBranding { Name = "Al-Noor" });
        IRenderedComponent<OrganisationSettingsPage> page = RenderAs(DefaultServerAnswers.ADMIN);
        LoseTheRole();

        if (sent.EndsWith("form", StringComparison.Ordinal))
            page.Find(sent).Submit();
        else
            page.Find(sent).Change("9");

        page.WaitForAssertion(() => Assert.Equal("Only a workspace admin can do this.", page.Find("h1 + p").TextContent));
        Assert.Empty(page.FindAll("form"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_page_fits_a_phone(string code)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
            [new SettingChange { Setting = OrganisationSetting.AttachmentSizeLimit, From = ["25"], To = ["40"], ChangedBy = "Huda", ChangedAt = NINE_UTC }]);

        AssertFitsAPhone(RenderAs(DefaultServerAnswers.ADMIN));
    }

    /// <summary>Has Hasana refuse everything on the page that only a workspace admin may do.</summary>
    private void LoseTheRole()
    {
        Server.Refuse<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default), Refusal.NotWorkspaceAdmin);
        Server.Refuse<IOrganisationSettingsService, int>(service => service.CountFormsOpenToAnyoneAsync(default), Refusal.NotWorkspaceAdmin);
        Server.Refuse<IOrganisationSettingsService>(service => service.ChangeAsync(default!, default), Refusal.NotWorkspaceAdmin);
        Server.Refuse<IOrganisationBrandingService>(service => service.ChangeAsync(default!, default), Refusal.NotWorkspaceAdmin);
        Server.Refuse<IWeeklyCapacityService>(service => service.SetDefaultAsync(default!, default), Refusal.NotWorkspaceAdmin);
    }

    private OrganisationSettingsForm SentForm() => Assert.Single(Server.Sent<IOrganisationSettingsService, OrganisationSettingsForm>(service => service.ChangeAsync(default!, default)));

    private void AnswerMissing(MissingAuthenticatorCodes missing) =>
        Server.Answer<IOrganisationSettingsService, MissingAuthenticatorCodes>(service => service.GetMissingAuthenticatorCodesAsync(default), missing);

    private IRenderedComponent<OrganisationSettingsPage> RenderAs(SignedInPerson person) =>
        Render<OrganisationSettingsPage>(parameters => parameters.AddCascadingValue(person));

    private static IEnumerable<string?> Presets(IRenderedComponent<OrganisationSettingsPage> page) =>
        page.FindAll("#due-date-reasons-0, #due-date-reasons-1, #due-date-reasons-2").Select(input => input.GetAttribute("value"));
}
