using Hasana.Application.Refusals;
using Hasana.Application.Settings;

namespace Hasana.Application.Tests;

public sealed class OrganisationSettingsFormTests
{
    [Fact]
    public void A_new_form_holds_the_defaults_and_has_no_refusals()
    {
        OrganisationSettingsForm form = new();

        Assert.Equal(6, form.MemberCapacity);
        Assert.Equal(14, form.BacklogCompletionWindowDays);
        Assert.Empty(form.DueDateReasonPresets);
        Assert.Empty(FormRefusals.Of(form));
    }

    [Fact]
    public void Each_number_under_1_is_refused_in_the_order_the_page_asks()
    {
        OrganisationSettingsForm form = new() { MemberCapacity = 0, BacklogCompletionWindowDays = -3, AttachmentSizeLimitMegabytes = 0 };

        Assert.Equal(
            [Refusal.InvalidMemberCapacity, Refusal.InvalidBacklogCompletionWindow, Refusal.InvalidAttachmentSizeLimit],
            FormRefusals.Of(form));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_preset_needs_a_name(string name) =>
        Assert.Equal([Refusal.InvalidDueDateReasonPreset], FormRefusals.Of(new OrganisationSettingsForm { DueDateReasonPresets = ["Scope changed", name] }));

    [Fact]
    public void A_preset_name_longer_than_the_limit_is_refused()
    {
        string name = new('x', OrganisationSettings.MAX_DUE_DATE_REASON_PRESET_LENGTH + 1);

        Assert.Equal([Refusal.InvalidDueDateReasonPreset], FormRefusals.Of(new OrganisationSettingsForm { DueDateReasonPresets = [name] }));
    }

    [Fact]
    public void More_presets_than_the_limit_are_refused()
    {
        string[] presets = Enumerable.Range(1, OrganisationSettings.MAX_DUE_DATE_REASON_PRESETS + 1).Select(number => $"Reason {number}").ToArray();

        Assert.Equal([Refusal.InvalidDueDateReasonPreset], FormRefusals.Of(new OrganisationSettingsForm { DueDateReasonPresets = presets }));
    }

    [Fact]
    public void Two_presets_named_alike_are_refused()
    {
        OrganisationSettingsForm form = new() { DueDateReasonPresets = ["Scope changed", "scope changed "] };

        Assert.Equal([Refusal.DuplicateDueDateReasonPreset], FormRefusals.Of(form));
    }

    [Theory]
    [InlineData("Other")]
    [InlineData(" OTHER ")]
    [InlineData("o t h e r")]
    [InlineData("أخرى")]
    public void A_preset_named_Other_is_refused(string name) =>
        Assert.Equal([Refusal.OtherDueDateReasonPreset], FormRefusals.Of(new OrganisationSettingsForm { DueDateReasonPresets = ["Scope changed", name] }));

    [Fact]
    public void A_preset_whose_name_only_starts_with_Other_is_allowed() =>
        Assert.Empty(FormRefusals.Of(new OrganisationSettingsForm { DueDateReasonPresets = ["Other team busy"] }));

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
}
