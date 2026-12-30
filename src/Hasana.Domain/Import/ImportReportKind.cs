namespace Hasana.Domain.Import;

/// <summary>What an entry of the Import report says did not arrive as Asana held it.</summary>
public enum ImportReportKind
{
    /// <summary>A Backlog dropped the start date Asana gave the project.</summary>
    StartDateDropped,

    /// <summary>A Backlog dropped the due date Asana gave the project.</summary>
    TargetFinishDropped,

    /// <summary>A Backlog dropped the project's completion in Asana and arrived archived.</summary>
    CompletionDropped,

    /// <summary>The project has no Project owner: its owner in Asana is no active person who works on the owning team's projects.</summary>
    OwnerDropped,

    /// <summary>A status update of the project or goal was dropped: the project is a Backlog, or Asana gave the update no status Hasana has.</summary>
    StatusUpdateDropped,

    /// <summary>A milestone arrived in a Backlog as an ordinary task, its date as the Due date.</summary>
    MilestoneMadeTask,

    /// <summary>The portfolio is archived in Asana and was left out.</summary>
    PortfolioArchived,

    /// <summary>Asana did not share the portfolio, or what it lists, with the crawl, and it was left out.</summary>
    PortfolioUnavailable,

    /// <summary>The portfolio listed a project or portfolio in Asana that the load did not bring in.</summary>
    PortfolioItemDropped,

    /// <summary>Someone who could edit the portfolio in Asana does not work on the owning team's projects, so may no longer change it.</summary>
    PortfolioEditingLost,

    /// <summary>An Asana team the private portfolio was shared with, whose people were not made Portfolio members.</summary>
    PortfolioTeamDropped,

    /// <summary>A task arrived without the start date Asana gave it, which Hasana's rules for a Start date refuse.</summary>
    TaskStartDateDropped,

    /// <summary>A dependency was dropped: the load did not bring in both of its tasks.</summary>
    DependencyEndMissing,

    /// <summary>A dependency was dropped: it would have made a task wait on itself, directly or through others.</summary>
    DependencyCircleDropped,

    /// <summary>A dependency was dropped: one of its tasks has the most dependencies a task may have.</summary>
    DependencyPastLimitDropped,

    /// <summary>A dependency was dropped: one of its tasks was deleted before the load could make it.</summary>
    DependencyEndDeleted,

    /// <summary>A status update arrived with its title or a text part cut to the length Hasana keeps.</summary>
    StatusUpdateShortened,

    /// <summary>Someone Asana named as the author of status updates of the project or goal but no longer lists among its users; those updates show a Former Asana user.</summary>
    StatusUpdateAuthorDropped,

    /// <summary>The load brought in status updates without the comments they may have in Asana; one entry about the whole load says it.</summary>
    StatusUpdateCommentsLeftOut,

    /// <summary>The project arrived Private with its Asana members: Asana gave no privacy setting Hasana knows.</summary>
    ProjectPrivacyUnknown,

    /// <summary>A task arrived with comments whose author Asana did not name; those comments show a Former Asana user.</summary>
    CommentAuthorMissing,

    /// <summary>The goal had no dates in Asana and arrived for the goal year of its newest status update there, or else of the import.</summary>
    GoalPeriodGiven,

    /// <summary>Asana worked the goal out from the tasks of its projects; it arrived measured by hand at Asana's figure.</summary>
    GoalMeasuredByProjectTasks,

    /// <summary>Asana worked the goal out from the tasks connected to it; it arrived measured by hand at Asana's figure.</summary>
    GoalMeasuredByTasks,

    /// <summary>Another tool measured the goal through Asana; it arrived measured by hand at Asana's figure.</summary>
    GoalMeasuredOutside,

    /// <summary>The goal, measured by hand in Asana, arrived with no measure: Asana gave no start and target Hasana can measure between.</summary>
    GoalByHandDropped,

    /// <summary>As <see cref="GoalByHandDropped" />, of a goal Asana worked out from the tasks of its projects.</summary>
    GoalByProjectTasksDropped,

    /// <summary>As <see cref="GoalByHandDropped" />, of a goal Asana worked out from the tasks connected to it.</summary>
    GoalByTasksDropped,

    /// <summary>As <see cref="GoalByHandDropped" />, of a goal another tool measured through Asana.</summary>
    GoalByOutsideDropped,

    /// <summary>The goal summed its sub-goals in Asana, which gave no target to measure up to; it arrived as their average.</summary>
    GoalSumMadeAverage,

    /// <summary>The goal has no Goal owner: its owner in Asana is no active person who may own it.</summary>
    GoalOwnerDropped,

    /// <summary>Someone who could edit the goal in Asana may not change it.</summary>
    GoalEditingLost,

    /// <summary>An Asana team the private goal was shared with, whose people were not made Goal members.</summary>
    GoalSharedTeamDropped,

    /// <summary>Something connected to the goal in Asana was left out: the load did not bring it in.</summary>
    GoalItemDropped,

    /// <summary>A sub-goal was left out of the goal: it would have closed a circle of goals.</summary>
    GoalCircleDropped,

    /// <summary>A task connected to the goal in Asana, which a goal in Hasana does not take.</summary>
    GoalTaskDropped,

    /// <summary>Asana did not share what is connected to the goal, which arrived with nothing connected.</summary>
    GoalItemsUnavailable,

    /// <summary>A project whose milestones the goal counted in Asana arrived as a Backlog, which has none to count.</summary>
    GoalBacklogNotCounted,

    /// <summary>The automatic goal, or a sub-goal it counts, lost some of what it counted in Asana; the entry holds its figure there and the one it arrived at.</summary>
    GoalFigureChanged,

    /// <summary>The load brought in goals without their comments and history in Asana; one entry about the whole load says it.</summary>
    GoalCommentsLeftOut,

    /// <summary>Something connected to the goal that Asana did not share, neither its name nor what it is.</summary>
    GoalItemWithheld,

    /// <summary>A sub-goal the goal counted in Asana arrived without a measure, so counts for nothing.</summary>
    GoalSubgoalUnmeasured,

    /// <summary>A sub-goal the goal counts arrived at another figure than it was at in Asana.</summary>
    GoalSubgoalChanged,

    /// <summary>The closed goal arrived closed at the import: Asana gave no closing day, and no status update that says its result.</summary>
    GoalClosingDayMissing,

    /// <summary>The goal arrived as an Organisation goal: Asana gave it no team, though it was no company goal there.</summary>
    GoalTeamMissing,

    /// <summary>Asana did not share the list of the project's task templates; they were left out.</summary>
    TaskTemplatesUnavailable,

    /// <summary>Asana did not share a task template of the project; it was left out.</summary>
    TaskTemplateUnavailable,

    /// <summary>The project has more task templates in Asana than a project keeps here, and this one was left out.</summary>
    TaskTemplatePastLimit,

    /// <summary>The Task template gives its tasks to nobody: Asana tells no assignee.</summary>
    TaskTemplateAssignsNobody,

    /// <summary>A follower of the task template in Asana who is no active person was left off.</summary>
    TaskTemplateFollowerDropped,

    /// <summary>A project that lists the task template's task in Asana was left off: it is not imported.</summary>
    TaskTemplateProjectDropped,

    /// <summary>A file or link of the task template that Asana did not give was left off.</summary>
    TaskTemplateFileDropped,

    /// <summary>A value of the task template for a custom field the project does not have was left off.</summary>
    TaskTemplateFieldDropped,

    /// <summary>A Backlog made a milestone of the task template an ordinary task.</summary>
    TaskTemplateMilestoneDropped,

    /// <summary>An approval of the task template arrived as an ordinary task.</summary>
    TaskTemplateApprovalDropped,

    /// <summary>A task of the template arrived without its start date, which Hasana's rules for a Start date refuse.</summary>
    TaskTemplateStartDateDropped,

    /// <summary>A task of the template is due after more Working days in Asana than a template keeps, and arrived with the most.</summary>
    TaskTemplateDaysShortened,

    /// <summary>A task of the template arrived without its dependencies: Asana does not tell which subtasks they join.</summary>
    TaskTemplateDependenciesDropped,

    /// <summary>A subtask of the task template was left out: it is a heading, or is past the most subtasks a template holds.</summary>
    TaskTemplateSubtaskDropped,

    /// <summary>The load brought in Task templates without their tags and comments in Asana; one entry about the whole load says it.</summary>
    TaskTemplateDetailsLeftOut,

    /// <summary>The project template was left out; the entry holds its team, its roles and the newest imported project made from it.</summary>
    ProjectTemplateLeftOut,

    /// <summary>Asana did not share the project templates of a team, which the entry names.</summary>
    ProjectTemplatesUnavailable,

    /// <summary>Asana did not share the list of its teams, through which the project templates are found; one entry about the whole load says it.</summary>
    ProjectTemplateTeamsUnavailable,

    /// <summary>The crawl was made before Hasana read task templates and project templates, so the load has none; one entry about the whole load says it.</summary>
    TemplatesNotCrawled,

    /// <summary>The load brought in no forms or rules, which Asana lets no program read; one entry about the whole load says it.</summary>
    FormsAndRulesLeftOut,

    /// <summary>The project arrived with its description cut to the length Hasana keeps.</summary>
    ProjectDescriptionShortened,

    /// <summary>A file or link of the task that Asana did not give or Hasana did not download was left off.</summary>
    TaskFileDropped,

    /// <summary>An approval still pending in Asana arrived as an ordinary task.</summary>
    ApprovalPendingMadeTask,

    /// <summary>An approval approved in Asana arrived as an ordinary task.</summary>
    ApprovalApprovedMadeTask,

    /// <summary>An approval rejected in Asana arrived as an ordinary task.</summary>
    ApprovalRejectedMadeTask,

    /// <summary>An approval Asana had changes requested on arrived as an ordinary task.</summary>
    ApprovalChangesRequestedMadeTask,

    /// <summary>An approval Asana gave no status Hasana knows arrived as an ordinary task.</summary>
    ApprovalMadeTask,

    /// <summary>Asana did not share the project's list of tasks, and no earlier crawl read it; it was left out.</summary>
    TasksUnavailable,

    /// <summary>Asana did not share the project's list of tasks with the latest crawl; the one an earlier crawl read was used.</summary>
    TasksOutdated,

    /// <summary>As <see cref="TasksUnavailable" />, of the project's list of sections.</summary>
    SectionsUnavailable,

    /// <summary>As <see cref="TasksOutdated" />, of the project's list of sections.</summary>
    SectionsOutdated,

    /// <summary>As <see cref="TasksUnavailable" />, of the project's list of status updates.</summary>
    StatusUpdatesUnavailable,

    /// <summary>As <see cref="TasksOutdated" />, of the project's list of status updates.</summary>
    StatusUpdatesOutdated,

    /// <summary>As <see cref="TasksUnavailable" />, of the task's list of subtasks.</summary>
    SubtasksUnavailable,

    /// <summary>As <see cref="TasksOutdated" />, of the task's list of subtasks.</summary>
    SubtasksOutdated,

    /// <summary>As <see cref="TasksUnavailable" />, of the task's comments.</summary>
    CommentsUnavailable,

    /// <summary>As <see cref="TasksOutdated" />, of the task's comments.</summary>
    CommentsOutdated,

    /// <summary>As <see cref="TasksUnavailable" />, of the task's list of files and links.</summary>
    AttachmentsUnavailable,

    /// <summary>As <see cref="TasksOutdated" />, of the task's list of files and links.</summary>
    AttachmentsOutdated,

    /// <summary>A duration of the task that a Duration field cannot hold, negative or too long, was left off.</summary>
    TaskDurationDropped,

    /// <summary>As <see cref="TaskDurationDropped" />, of a task of the task template.</summary>
    TaskTemplateDurationDropped,
}
