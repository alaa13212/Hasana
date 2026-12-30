using Hasana.Domain.Rules;

namespace Hasana.Application.LiveUpdates;

/// <summary>The kind and id of an item that browsers watch and that live updates name.</summary>
public readonly record struct LiveItem(LiveItemKind Kind, long Id)
{
    /// <summary>The id of <see cref="ProjectList" />.</summary>
    private const long PROJECT_LIST_ID = 0;

    /// <summary>The id of <see cref="PortfolioList" />.</summary>
    private const long PORTFOLIO_LIST_ID = 0;

    /// <summary>The id of <see cref="GoalList" />.</summary>
    private const long GOAL_LIST_ID = 0;

    /// <summary>The workspace's list of projects.</summary>
    public static LiveItem ProjectList => new(LiveItemKind.ProjectList, PROJECT_LIST_ID);

    /// <summary>The workspace's list of portfolios.</summary>
    public static LiveItem PortfolioList => new(LiveItemKind.PortfolioList, PORTFOLIO_LIST_ID);

    /// <summary>The workspace's lists of goals.</summary>
    public static LiveItem GoalList => new(LiveItemKind.GoalList, GOAL_LIST_ID);

    /// <summary>The workspace's import from Asana.</summary>
    public static LiveItem Import => new(LiveItemKind.Import, 0);

    /// <summary>The mapping of the crawled Asana projects and portfolios to teams and of the Asana users to people.</summary>
    public static LiveItem ImportMapping => new(LiveItemKind.ImportMapping, 0);

    /// <summary>The pictures of the workspace's people.</summary>
    public static LiveItem PersonPictures => new(LiveItemKind.PersonPictures, 0);

    /// <summary>When the organisation's Daily routine shows, for whom and with which steps.</summary>
    public static LiveItem DailyRoutineSettings => new(LiveItemKind.DailyRoutineSettings, 0);

    /// <summary>What names a change to the Rules of <paramref name="holder" />.</summary>
    public static LiveItem RulesOf(RuleHolder holder) => RulesOf(holder, LiveItemKind.Project);

    /// <summary>What names a change to the runs of the Rules of <paramref name="holder" />.</summary>
    public static LiveItem RuleRunsOf(RuleHolder holder) => RulesOf(holder, LiveItemKind.RuleRuns);

    /// <summary>Whether it is a task, a portfolio, a project, or a project's Custom fields or tags, which <see cref="LiveUpdateMessages.WATCH_ALL" /> takes.</summary>
    public bool IsWatchedInLists() => Kind is LiveItemKind.Task or LiveItemKind.Portfolio || IsOfProject();

    /// <summary>Whether it is a project, its Custom fields or its tags, which whoever may read the project may watch.</summary>
    public bool IsOfProject() => Kind is LiveItemKind.Project or LiveItemKind.ProjectFields or LiveItemKind.ProjectTags;

    /// <summary>Whether it is one of the workspace's lists of projects, portfolios or goals.</summary>
    public bool IsWorkspaceList() => Kind is LiveItemKind.ProjectList or LiveItemKind.PortfolioList or LiveItemKind.GoalList;

    /// <summary>The name of the group of connections watching this item.</summary>
    public string ToGroupName() => $"{Kind}:{Id}";

    /// <summary>What names a change to the Rules of <paramref name="holder" />, for a project by <paramref name="ofProject" />.</summary>
    private static LiveItem RulesOf(RuleHolder holder, LiveItemKind ofProject) => holder switch
    {
        { TeamId: { } teamId } => new LiveItem(LiveItemKind.IntakeRules, teamId),
        { PersonId: { } personId } => new LiveItem(LiveItemKind.MyRules, personId),
        _ => new LiveItem(ofProject, holder.ProjectId!.Value),
    };
}
