using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Goals;
using Hasana.Domain.Organisations;

namespace Hasana.Application.Settings;

/// <summary>What a workspace admin sets on the Organisation settings page.</summary>
public sealed class OrganisationSettingsForm
{
    [PositiveNumber(Refusal.InvalidMemberCapacity)]
    public int MemberCapacity { get; set; } = Organisation.DEFAULT_MEMBER_CAPACITY;

    [PositiveNumber(Refusal.InvalidBacklogCompletionWindow)]
    public int BacklogCompletionWindowDays { get; set; } = Organisation.DEFAULT_BACKLOG_COMPLETION_WINDOW_DAYS;

    /// <summary>The Due date reason presets in the order offered, without Other, which always follows them.</summary>
    [ValidReasonPresets]
    [DistinctNames(Refusal.DuplicateDueDateReasonPreset)]
    [NotOtherReason]
    public IReadOnlyList<string> DueDateReasonPresets { get; set; } = [];

    /// <summary>The largest file a member attaches, in megabytes.</summary>
    [PositiveNumber(Refusal.InvalidAttachmentSizeLimit)]
    public int AttachmentSizeLimitMegabytes { get; set; } = Organisation.DEFAULT_ATTACHMENT_SIZE_LIMIT_MEGABYTES;

    /// <summary>The month goal years start, from 1.</summary>
    [PositiveNumber(Refusal.InvalidGoalYearStartMonth, Max = GoalYear.MONTHS)]
    public int GoalYearStartMonth { get; set; } = GoalYear.DEFAULT_START_MONTH;

    /// <summary>Whether every password account must have an authenticator code.</summary>
    public bool IsAuthenticatorCodeRequired { get; set; }

    /// <summary>The values the form holds.</summary>
    public OrganisationSettingValues ToValues() => new()
    {
        MemberCapacity = MemberCapacity,
        BacklogCompletionWindowDays = BacklogCompletionWindowDays,
        DueDateReasonPresets = DueDateReasonPresets,
        AttachmentSizeLimitMegabytes = AttachmentSizeLimitMegabytes,
        GoalYearStartMonth = GoalYearStartMonth,
        IsAuthenticatorCodeRequired = IsAuthenticatorCodeRequired,
    };
}
