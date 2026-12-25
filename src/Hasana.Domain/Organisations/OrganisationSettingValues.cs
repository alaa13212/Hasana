namespace Hasana.Domain.Organisations;

/// <summary>The values of the organisation settings a workspace admin changes.</summary>
public sealed record OrganisationSettingValues
{
    /// <summary>The open tasks a member carries before triage shows them at capacity.</summary>
    public int MemberCapacity { get; init; }

    /// <summary>The days of completed work a Backlog shows by default.</summary>
    public int BacklogCompletionWindowDays { get; init; }

    /// <summary>The Due date reason presets in the order offered, without Other.</summary>
    public IReadOnlyList<string> DueDateReasonPresets { get; init; } = [];

    /// <summary>The largest file a member attaches, in megabytes.</summary>
    public int AttachmentSizeLimitMegabytes { get; init; }

    /// <summary>The month goal years start, from 1.</summary>
    public int GoalYearStartMonth { get; init; }

    /// <summary>Whether every password account must have an authenticator code.</summary>
    public bool IsAuthenticatorCodeRequired { get; init; }

    /// <summary>Whether Hasana sends push messages to anyone.</summary>
    public bool IsPushOn { get; init; }

    /// <summary>Whether Hasana sends messages in Slack to anyone, once it is connected.</summary>
    public bool IsSlackOn { get; init; }

    /// <summary>Whether messages in Slack may name work that not everyone in the workspace may read.</summary>
    public bool CanSlackNamePrivateWork { get; init; }

    /// <summary>The Reminder hour, from 0 to 23.</summary>
    public int ReminderHour { get; init; }

    /// <summary>Whether a Report shows figures about named people to those above them.</summary>
    public bool HasNamedFigures { get; init; }

    /// <summary>Whether a Form can be opened to anyone, with or without an account.</summary>
    public bool CanOpenFormsToAnyone { get; init; }
}
