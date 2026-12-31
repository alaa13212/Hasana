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

    /// <summary>Whether Daily checks are on.</summary>
    DailyChecks,

    /// <summary>One Daily check: made, deleted, or its time, its language or its reasons to mention people changed.</summary>
    DailyCheck,

    /// <summary>The members of a channel its Daily check never lists.</summary>
    DailyCheckLeftOut,

    /// <summary>The emoji in a Slack status that keep a member out of a Daily check.</summary>
    DailyCheckLeaveEmoji,

    /// <summary>The Skip dates of a Daily check.</summary>
    DailyCheckSkipDates,

    /// <summary>The tie of one person to a Slack account for Daily checks: made or removed.</summary>
    SlackTie,

    /// <summary>Whether a team takes work: it was retired, brought back or deleted.</summary>
    TeamStanding,

    /// <summary>The issuer, client id and email domains of the sign-in provider.</summary>
    SignInProvider,

    /// <summary>The client secret of the sign-in provider, when nothing else of it changed.</summary>
    SignInProviderSecret,

    /// <summary>Whether people may sign in with a password.</summary>
    PasswordSignIn,

    /// <summary>Whether a person was deactivated or reactivated.</summary>
    PersonStanding,

    /// <summary>Whether a person is a workspace admin.</summary>
    WorkspaceAdmin,

    /// <summary>A password reset link a workspace admin made to pass on to its person.</summary>
    PasswordResetLink,

    /// <summary>A person's authenticator code, removed without giving it.</summary>
    AuthenticatorCode,

    TimeZone,
    WorkWeek,
    DefaultLanguage,

    /// <summary>The Organisation default of the Weekly capacity of one measure.</summary>
    WeeklyCapacity,

    /// <summary>Whether people have a Daily routine.</summary>
    DailyRoutine,

    /// <summary>Whether everyone or chosen teams have the Daily routine, and which teams.</summary>
    DailyRoutinePeople,

    DailyRoutineSteps,

    DailyRoutineDeadline,

    /// <summary>How long before the deadline the Daily routine reminds, if at all.</summary>
    DailyRoutineReminder,

    DailyRoutineSkipDates,
}
