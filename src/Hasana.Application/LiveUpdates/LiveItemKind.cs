namespace Hasana.Application.LiveUpdates;

/// <summary>What kind of item a live update names.</summary>
public enum LiveItemKind
{
    /// <summary>The workspace's list of projects.</summary>
    ProjectList,

    /// <summary>A project, whose List view shows its tasks and sections.</summary>
    Project,

    /// <summary>A task, whose pane shows its name, description, status and subtasks.</summary>
    Task,

    /// <summary>A team's Intake, whose page lists the tasks waiting in it and the team's Offered forms.</summary>
    Intake,

    /// <summary>The custom fields of a project, named by the project's id.</summary>
    ProjectFields,

    /// <summary>The tags of a project, named by the project's id.</summary>
    ProjectTags,

    /// <summary>The drafts of one person, their uploads that are not posted, sent or saved yet and the Text pictures they added, named by the person's id, which only that person watches.</summary>
    Drafts,

    /// <summary>The import from Asana, which only workspace admins watch.</summary>
    Import,

    /// <summary>The Inbox of one person, named by the person's id, which only that person watches.</summary>
    Inbox,

    /// <summary>The My Tasks and Today strip of one person, named by the person's id, which only that person watches.</summary>
    MyWork,

    /// <summary>The mapping of the crawled Asana projects, portfolios and users, which workspace admins and the leads who sign a row watch.</summary>
    ImportMapping,

    /// <summary>The saved searches of one person, named by the person's id, which only that person watches.</summary>
    SavedSearches,

    /// <summary>The Pins of one person, named by the person's id, which only that person watches.</summary>
    Pins,

    /// <summary>A team's Workload, named by the team's id.</summary>
    Workload,

    /// <summary>The calendar of a team and those below it, named by the team's id.</summary>
    TeamCalendar,

    /// <summary>The workspace's list of portfolios.</summary>
    PortfolioList,

    /// <summary>A portfolio, whose page lists its projects, named by the portfolio's id.</summary>
    Portfolio,

    /// <summary>A portfolio's Workload, named by the portfolio's id.</summary>
    PortfolioWorkload,

    /// <summary>The workspace's lists of goals: the Organisation's, each team's and each person's.</summary>
    GoalList,

    /// <summary>A goal, named by the goal's id.</summary>
    Goal,

    /// <summary>The Widgets on the Home page of one person, named by the person's id, which only that person watches.</summary>
    HomePage,

    /// <summary>The runs of a project's Rules, named by the project's id.</summary>
    RuleRuns,

    /// <summary>The Private notes of one person, named by the person's id, which only that person watches.</summary>
    PrivateNotes,

    /// <summary>The Rules of a team's Intake and their runs, named by the team's id.</summary>
    IntakeRules,

    /// <summary>The Rules of one person on their My Tasks and the runs of those, named by the person's id, which only that person watches.</summary>
    MyRules,

    /// <summary>Which picture each person of the workspace has.</summary>
    PersonPictures,

    /// <summary>How a person's Daily routine of today ended, the update of today they saved, or their roles, which can give them one, named by the person's id, which only that person watches.</summary>
    DailyRoutine,

    /// <summary>When the organisation's Daily routine shows, for whom and with which steps.</summary>
    DailyRoutineSettings,
}
