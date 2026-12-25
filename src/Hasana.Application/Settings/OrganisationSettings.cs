using Hasana.Domain.Goals;
using Hasana.Domain.Organisations;

namespace Hasana.Application.Settings;

/// <summary>The organisation settings new work follows, and the install's upload ceiling they stay within.</summary>
public sealed record OrganisationSettings
{
    /// <summary>The most Due date reason presets an organisation keeps, not counting Other.</summary>
    public const int MAX_DUE_DATE_REASON_PRESETS = 20;

    /// <summary>The most characters a Due date reason preset's name has, trimmed.</summary>
    public const int MAX_DUE_DATE_REASON_PRESET_LENGTH = 100;

    /// <summary>Other's name in each listed language, which no Due date reason preset takes.</summary>
    public static readonly IReadOnlyList<string> OTHER_REASON_NAMES = ["Other", "أخرى"];

    /// <summary>The open tasks a member carries before triage shows them at capacity.</summary>
    public int MemberCapacity { get; init; } = Organisation.DEFAULT_MEMBER_CAPACITY;

    /// <summary>The days of completed work a Backlog shows by default.</summary>
    public int BacklogCompletionWindowDays { get; init; } = Organisation.DEFAULT_BACKLOG_COMPLETION_WINDOW_DAYS;

    /// <summary>The Due date reason presets in the order offered; Other always follows them and is never one of them.</summary>
    public IReadOnlyList<string> DueDateReasonPresets { get; init; } = [];

    /// <summary>The largest file a member attaches, in megabytes; never more than <see cref="UploadCeilingMegabytes" />.</summary>
    public int AttachmentSizeLimitMegabytes { get; init; } = Organisation.DEFAULT_ATTACHMENT_SIZE_LIMIT_MEGABYTES;

    /// <summary>The month goal years start, from 1.</summary>
    public int GoalYearStartMonth { get; init; } = GoalYear.DEFAULT_START_MONTH;

    /// <summary>Whether every password account must have an authenticator code.</summary>
    public bool IsAuthenticatorCodeRequired { get; init; }

    /// <summary>Whether Hasana sends push messages to anyone.</summary>
    public bool IsPushOn { get; init; } = true;

    /// <summary>Whether Hasana sends messages in Slack to anyone, once it is connected.</summary>
    public bool IsSlackOn { get; init; } = true;

    /// <summary>Whether messages in Slack may name work that not everyone in the workspace may read.</summary>
    public bool CanSlackNamePrivateWork { get; init; }

    /// <summary>The Reminder hour, from 0 to 23, in the organisation's time zone.</summary>
    public int ReminderHour { get; init; } = Organisation.DEFAULT_REMINDER_HOUR;

    /// <summary>Whether a Report shows figures about named people to those above them; off, each person sees only their own.</summary>
    public bool HasNamedFigures { get; init; } = true;

    /// <summary>Whether a Form can be opened to anyone, with or without an account.</summary>
    public bool CanOpenFormsToAnyone { get; init; }

    /// <summary>The install's upload ceiling in megabytes, set in install configuration.</summary>
    public int UploadCeilingMegabytes { get; init; }

    /// <summary>The settings <paramref name="organisation" /> holds, with its attachment size limit kept within the upload ceiling.</summary>
    public static OrganisationSettings From(Organisation organisation, int uploadCeilingMegabytes) => new()
    {
        MemberCapacity = organisation.MemberCapacity,
        BacklogCompletionWindowDays = organisation.BacklogCompletionWindowDays,
        DueDateReasonPresets = organisation.DueDateReasonPresets,
        AttachmentSizeLimitMegabytes = organisation.AttachmentSizeLimitWithin(uploadCeilingMegabytes),
        GoalYearStartMonth = organisation.GoalYearStartMonth,
        IsAuthenticatorCodeRequired = organisation.IsAuthenticatorCodeRequired,
        IsPushOn = organisation.IsPushOn,
        IsSlackOn = organisation.IsSlackOn,
        CanSlackNamePrivateWork = organisation.CanSlackNamePrivateWork,
        ReminderHour = organisation.ReminderHour,
        HasNamedFigures = organisation.HasNamedFigures,
        CanOpenFormsToAnyone = organisation.CanOpenFormsToAnyone,
        UploadCeilingMegabytes = uploadCeilingMegabytes,
    };

    /// <summary>A form holding these settings, for a workspace admin to change.</summary>
    public OrganisationSettingsForm ToForm() => OrganisationSettingsForm.From(this);
}
