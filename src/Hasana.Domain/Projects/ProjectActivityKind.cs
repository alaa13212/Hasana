namespace Hasana.Domain.Projects;

/// <summary>What a Project activity entry records.</summary>
public enum ProjectActivityKind
{
    /// <summary>The Project description changed.</summary>
    DescriptionChanged,

    /// <summary>The Visibility changed, from and to the Visibility.</summary>
    VisibilityChanged,

    /// <summary>The Review rules changed.</summary>
    ReviewRulesChanged,

    /// <summary>The Project owner changed, from and to a person or nobody.</summary>
    OwnerChanged,

    /// <summary>A person's Project role was given, relabelled or taken away.</summary>
    RoleChanged,

    /// <summary>A Key resource was added.</summary>
    KeyResourceAdded,

    /// <summary>A Key resource was taken off.</summary>
    KeyResourceRemoved,

    /// <summary>A workspace admin restored a Key resource.</summary>
    KeyResourceRestored,

    /// <summary>A Status update was posted.</summary>
    StatusUpdatePosted,

    /// <summary>A Status update was deleted.</summary>
    StatusUpdateDeleted,

    /// <summary>The project was completed.</summary>
    Completed,

    /// <summary>The completed project was reopened.</summary>
    Reopened,

    /// <summary>The project was archived.</summary>
    Archived,

    /// <summary>The archived project was brought back.</summary>
    Unarchived,

    /// <summary>The Status cadence changed, from and to a cadence.</summary>
    StatusCadenceChanged,

    /// <summary>A Recorded decision was recorded.</summary>
    DecisionRecorded,

    /// <summary>A Recorded decision was withdrawn.</summary>
    DecisionWithdrawn,

    /// <summary>A withdrawn Recorded decision was reinstated.</summary>
    DecisionReinstated,

    /// <summary>A Recorded decision came to supersede an earlier Recorded decision or a task's Decision.</summary>
    DecisionSuperseded,

    /// <summary>The Shift mode changed, from and to the Shift mode.</summary>
    ShiftModeChanged,

    /// <summary>The Delivery project's start date was set, moved or cleared, from and to a date.</summary>
    StartDateMoved,

    /// <summary>The Delivery project's Target finish was set, moved or cleared, from and to a date.</summary>
    TargetFinishMoved,

    /// <summary>A task of the project was marked a Milestone, with its name and id.</summary>
    MilestoneMarked,

    /// <summary>A Milestone of the project became an ordinary task, with its name and id.</summary>
    MilestoneUnmarked,

    /// <summary>A Milestone's date was set, moved or cleared, from and to a date, with its name and id.</summary>
    MilestoneMoved,

    /// <summary>A Milestone was reached by completing it, with its name and id.</summary>
    MilestoneReached,

    /// <summary>A Form was made, with its name.</summary>
    FormMade,

    /// <summary>A Form's texts, questions or the section its tasks go to changed, with its name.</summary>
    FormChanged,

    /// <summary>Where a Form sends its tasks changed, from the Form's name to the name of the team whose Intake it sends to now, or to nobody.</summary>
    FormTargetChanged,

    /// <summary>A Form was opened to everyone signed in, with its name.</summary>
    FormOpened,

    /// <summary>A Form was closed, with its name.</summary>
    FormClosed,

    /// <summary>A Form was offered on the Intake of the team that owns the project, with its name.</summary>
    FormOffered,

    /// <summary>A Form was taken off the forms its team offers, by hand or by sending elsewhere, with its name.</summary>
    FormTakenOffIntake,

    /// <summary>A Rule was made, with its name.</summary>
    RuleMade,

    /// <summary>A Rule's name, trigger or actions changed, with its name.</summary>
    RuleChanged,

    /// <summary>A Rule was switched on, with its name.</summary>
    RuleSwitchedOn,

    /// <summary>A Rule was switched off, with its name.</summary>
    RuleSwitchedOff,

    /// <summary>A Rule was deleted, with its name.</summary>
    RuleDeleted,

    /// <summary>A Form was opened to anyone with its link, with its name.</summary>
    FormOpenedToAnyone,

    /// <summary>A Form's link was replaced, with its name.</summary>
    FormLinkReplaced,

    /// <summary>A Form was deleted, with its name.</summary>
    FormDeleted,

    /// <summary>A deleted Form was brought back, with its name.</summary>
    FormRestored,

    /// <summary>The project was made.</summary>
    Made,

    /// <summary>The project was renamed, with its name before and after.</summary>
    Renamed,

    /// <summary>Another team owns the project, with the names of the team before and after.</summary>
    TeamChanged,
}
