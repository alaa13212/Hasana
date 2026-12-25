namespace Hasana.Domain.Organisations;

/// <summary>An organisation setting a workspace admin changes, as the change list names it.</summary>
public enum OrganisationSetting
{
    MemberCapacity,
    BacklogCompletionWindow,
    DueDateReasonPresets,
    AttachmentSizeLimit,
    AuthenticatorCodeRequirement,
    TeamSource,
    GroupMapping,
    OrganisationName,
    Logo,
    DarkLogo,
    BrandColour,
    DarkBrandColour,
    GoalYearStart,
    PushMessages,
    ReminderHour,
    NamedFigures,
    PublicForms,
    TurnstileKeys,
    SlackMessages,
    SlackPrivateNames,
    SlackConnection,

    /// <summary>Whether a team takes work: it was retired, brought back or deleted.</summary>
    TeamStanding,
}
