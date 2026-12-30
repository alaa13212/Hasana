using Hasana.Application.Refusals;
using Hasana.Application.Settings;

namespace Hasana.Application.Tests;

public sealed class OrganisationSettingsFormTests
{
    [Fact]
    public void A_new_form_holds_the_defaults_and_has_no_refusals()
    {
        OrganisationSettingsForm form = Form();

        Assert.Equal(6, form.MemberCapacity);
        Assert.Equal(14, form.BacklogCompletionWindowDays);
        Assert.Empty(form.DueDateReasonPresets);
        Assert.Empty(FormRefusals.Of(form));
    }

    [Fact]
    public void Each_number_under_1_is_refused_in_the_order_the_page_asks()
    {
        OrganisationSettingsForm form = Form();
        (form.MemberCapacity, form.BacklogCompletionWindowDays, form.AttachmentSizeLimitMegabytes) = (0, -3, 0);

        Assert.Equal(
            [Refusal.InvalidMemberCapacity, Refusal.InvalidBacklogCompletionWindow, Refusal.InvalidAttachmentSizeLimit],
            FormRefusals.Of(form));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_preset_needs_a_name(string name) =>
        Assert.Equal([Refusal.InvalidDueDateReasonPreset], FormRefusals.Of(Form(["Scope changed", name])));

    [Fact]
    public void A_preset_name_longer_than_the_limit_is_refused()
    {
        string name = new('x', OrganisationSettings.MAX_DUE_DATE_REASON_PRESET_LENGTH + 1);

        Assert.Equal([Refusal.InvalidDueDateReasonPreset], FormRefusals.Of(Form([name])));
    }

    [Fact]
    public void More_presets_than_the_limit_are_refused()
    {
        string[] presets = Enumerable.Range(1, OrganisationSettings.MAX_DUE_DATE_REASON_PRESETS + 1).Select(number => $"Reason {number}").ToArray();

        Assert.Equal([Refusal.InvalidDueDateReasonPreset], FormRefusals.Of(Form(presets)));
    }

    [Fact]
    public void Two_presets_named_alike_are_refused()
    {
        OrganisationSettingsForm form = Form("Scope changed", "scope changed ");

        Assert.Equal([Refusal.DuplicateDueDateReasonPreset], FormRefusals.Of(form));
    }

    [Theory]
    [InlineData("Other")]
    [InlineData(" OTHER ")]
    [InlineData("o t h e r")]
    [InlineData("أخرى")]
    public void A_preset_named_Other_is_refused(string name) =>
        Assert.Equal([Refusal.OtherDueDateReasonPreset], FormRefusals.Of(Form(["Scope changed", name])));

    [Fact]
    public void A_preset_whose_name_only_starts_with_Other_is_allowed() =>
        Assert.Empty(FormRefusals.Of(Form(["Other team busy"])));

    [Fact]
    public void A_settings_form_starts_from_the_settings_it_changes()
    {
        OrganisationSettings settings = new()
        {
            MemberCapacity = 9,
            BacklogCompletionWindowDays = 7,
            DueDateReasonPresets = ["Scope changed"],
            AttachmentSizeLimitMegabytes = 40,
        };

        OrganisationSettingsForm form = settings.ToForm();

        Assert.Equal((9, 7, 40), (form.MemberCapacity, form.BacklogCompletionWindowDays, form.AttachmentSizeLimitMegabytes));
        Assert.Equal(["Scope changed"], form.DueDateReasonPresets);
    }

    [Fact]
    public void Newer_settings_show_where_nothing_was_changed_and_what_was_changed_stays()
    {
        OrganisationSettingsForm form = Form();
        (form.MemberCapacity, form.ReminderHour) = (9, 10);

        form.Take(new OrganisationSettings { TimeZone = "Asia/Riyadh", WorkWeek = [DayOfWeek.Sunday], MemberCapacity = 7, BacklogCompletionWindowDays = 45 });

        Assert.Equal((9, 10, 45), (form.MemberCapacity, form.ReminderHour, form.BacklogCompletionWindowDays));
        Assert.Equal((6, 45), (form.Before.MemberCapacity, form.Before.BacklogCompletionWindowDays));
    }

    [Fact]
    public void Dropping_what_was_overtaken_shows_the_newer_value_of_a_setting_both_changed_and_keeps_the_rest()
    {
        OrganisationSettingsForm form = Form();
        (form.MemberCapacity, form.ReminderHour) = (9, 10);

        form.Take(new OrganisationSettings { TimeZone = "Asia/Riyadh", WorkWeek = [DayOfWeek.Sunday], MemberCapacity = 7 }, shouldDropOvertaken: true);

        Assert.Equal((7, 7, 10), (form.MemberCapacity, form.Before.MemberCapacity, form.ReminderHour));
    }

    [Fact]
    public void An_added_Skip_date_stays_when_only_the_day_turned_since_the_settings_were_read()
    {
        DateOnly today = new(2026, 12, 9);
        OrganisationSettingsForm form = new OrganisationSettings { TimeZone = "Asia/Riyadh", WorkWeek = [DayOfWeek.Sunday], DailyRoutineSkipDates = [today.AddDays(-1), today.AddDays(2)] }.ToForm();
        form.DailyRoutineSkipDates = [.. form.DailyRoutineSkipDates, today.AddDays(5)];

        form.DropPassedSkipDates(today);
        form.Take(new OrganisationSettings { TimeZone = "Asia/Riyadh", WorkWeek = [DayOfWeek.Sunday], DailyRoutineSkipDates = [today.AddDays(2)] }, shouldDropOvertaken: true);

        Assert.Equal([today.AddDays(2), today.AddDays(5)], form.DailyRoutineSkipDates);
        Assert.Equal([today.AddDays(2)], form.Before.DailyRoutineSkipDates);
    }

    private static OrganisationSettingsForm Form(params string[] presets)
    {
        OrganisationSettingsForm form = new OrganisationSettings { TimeZone = "Asia/Riyadh", WorkWeek = [DayOfWeek.Sunday] }.ToForm();
        form.DueDateReasonPresets = presets;
        return form;
    }
}
