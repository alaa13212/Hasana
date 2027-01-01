using Hasana.Application.AccessRequests;
using Hasana.Application.Activity;
using Hasana.Application.Appreciations;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Likes;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Pins;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Views;
using Hasana.Domain.Calendar;
using Hasana.Domain.GitHub;
using Hasana.Domain.Goals;
using Hasana.Domain.HomePages;
using Hasana.Domain.Pins;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.RemoteService;
using Hasana.Server.Client.Offline;
using System.Reflection;

namespace Hasana.Server.Client.Tests;

/// <summary>That every text in an answer stored on a device stands under an id that is checked before the copy is kept, or may be read by everybody.</summary>
public sealed class NamedItemsTests
{
    private const string PEOPLE = "Everybody may read the names of people.";
    private const string TEAMS = "Everybody may read the names of teams.";
    private const string OF_TASK = "Shows only with the task, whose id is recorded.";
    private const string OF_COPY = "Shows only with the project or task the copy is about, which is checked.";
    private const string MENTIONS = "MentionedItems reads the ids of the projects and tasks it mentions.";
    private const string MARKDOWN = "Names what its HTML does, whose ids are recorded.";
    private const string NOT_CHECKED = "Not checked: it stays until the project is read again.";
    private const string INBOX_NULL = "NamedItems answers null for an item that names a goal, portfolio, Rule, Form or crawl.";

    /// <summary>The reason for each text of each type in the answers of <see cref="NamedItems.NAMED" />.</summary>
    private static readonly NameCover COVER = new(new Dictionary<Type, IReadOnlyDictionary<string, string>>
    {
        [typeof(MyTasks)] = Of(),
        [typeof(MyTaskGroup)] = Of((nameof(MyTaskGroup.Name), "The person's own section.")),
        [typeof(MyTaskRow)] = Of((nameof(MyTaskRow.ProjectName), "MyTaskRow.ProjectId")),
        [typeof(TaskRow)] = Of((nameof(TaskRow.Name), "TaskRow.Id"), (nameof(TaskRow.StatusName), OF_TASK), (nameof(TaskRow.AssigneeTeamName), TEAMS)),
        [typeof(LikesView)] = Of((nameof(LikesView.Names), PEOPLE)),
        [typeof(OwedOfKind)] = Of(),
        [typeof(WaitedOn)] = Of((nameof(WaitedOn.Name), "WaitedOn.TaskId for a task; a person or a team otherwise, which everybody may read.")),
        [typeof(PersonSummary)] = Of((nameof(PersonSummary.Name), PEOPLE), (nameof(PersonSummary.Email), PEOPLE)),
        [typeof(InboxItemView)] = Of(
            (nameof(InboxItemView.Text), $"Names what Subject does, InboxItemView.TaskId or ProjectId. {INBOX_NULL}"),
            (nameof(InboxItemView.Subject), $"InboxItemView.TaskId or ProjectId. {INBOX_NULL}"),
            (nameof(InboxItemView.TaskProject), "InboxItemView.TaskProjectId, or ProjectId when that is null."),
            (nameof(InboxItemView.Asked), OF_TASK),
            (nameof(InboxItemView.Note), OF_TASK)),
        [typeof(ActorSummary)] = Of((nameof(ActorSummary.Name), $"{PEOPLE} {INBOX_NULL}"), (nameof(ActorSummary.Path), INBOX_NULL)),
        [typeof(AccessRequestView)] = Of((nameof(AccessRequestView.Reason), "NamedItems answers null for an item about an Access request.")),
        [typeof(InboxGroupView)] = Of((nameof(InboxGroupView.Text), INBOX_NULL), (nameof(InboxGroupView.Subject), INBOX_NULL)),
        [typeof(DateMove)] = Of(),
        [typeof(InboxItemStanding)] = Of(),
        [typeof(InboxQueueSummary)] = Of(),
        [typeof(IntakeGroup)] = Of((nameof(IntakeGroup.TeamName), TEAMS)),
        [typeof(IntakeRow)] = Of((nameof(IntakeRow.Name), "IntakeRow.Id"), (nameof(IntakeRow.StatusName), OF_TASK), (nameof(IntakeRow.ReturnNote), OF_TASK)),
        [typeof(ReassignmentRow)] = Of((nameof(ReassignmentRow.Name), "ReassignmentRow.Id"), (nameof(ReassignmentRow.StatusName), OF_TASK)),
        [typeof(MemberLoad)] = Of(),
        [typeof(ProjectSummary)] = Of((nameof(ProjectSummary.Name), "ProjectSummary.Id"), (nameof(ProjectSummary.TeamName), TEAMS)),
        [typeof(ProjectStatusReadout)] = Of(),
        [typeof(ProjectTally)] = Of(),
        [typeof(PinListing)] = Of(
            (nameof(PinListing.Name), "PinSubject.ProjectId, or SavedViewTarget.ProjectId for a project's view; everybody may read a team's. NamedItems answers null with a portfolio pinned."),
            (nameof(PinListing.PlaceName), "SavedViewTarget.ProjectId for a project; everybody may read the names of teams.")),
        [typeof(PinSubject)] = Of(),
        [typeof(SavedViewTarget)] = Of(),
        [typeof(TeamList)] = Of(),
        [typeof(TeamSummary)] = Of((nameof(TeamSummary.Name), TEAMS)),
        [typeof(TeamRights)] = Of(),
        [typeof(WidgetArrangement)] = Of(),
        [typeof(WidgetPlace)] = Of(),
        [typeof(CalendarSettings)] = Of((nameof(CalendarSettings.TimeZone), "The organisation's, which everybody may read.")),
        [typeof(TaskDetail)] = Of((nameof(TaskDetail.ProjectName), "TaskHomeView.ProjectId"), (nameof(TaskDetail.Name), OF_COPY), (nameof(TaskDetail.Description), MARKDOWN), (nameof(TaskDetail.DescriptionHtml), MENTIONS), (nameof(TaskDetail.StatusName), OF_COPY), (nameof(TaskDetail.ReturnNote), OF_COPY)),
        [typeof(SectionView)] = Of((nameof(SectionView.Name), "Shows only with its project or task, whose id is recorded or checked.")),
        [typeof(TaskHomeView)] = Of((nameof(TaskHomeView.ProjectName), "TaskHomeView.ProjectId"), (nameof(TaskHomeView.SectionName), "TaskHomeView.ProjectId")),
        [typeof(TaskFieldView)] = Of((nameof(TaskFieldView.Name), "The task's homes, whose ids are recorded, hold the field."), (nameof(TaskFieldView.Text), OF_COPY), (nameof(TaskFieldView.ProjectName), "TaskHomeView.ProjectId")),
        [typeof(CustomFieldOptionSummary)] = Of((nameof(CustomFieldOptionSummary.Name), "The task's homes, whose ids are recorded, hold the field.")),
        [typeof(TagSummary)] = Of((nameof(TagSummary.Name), "The task's homes, whose ids a task's copy records, list the tag. In the Inbox and a project's lists one that only another home lists is not checked: it stays until they are read again.")),
        [typeof(TaskRowFacets)] = Of(),
        [typeof(TaskRowValue)] = Of((nameof(TaskRowValue.Text), OF_COPY)),
        [typeof(FieldColumn)] = Of((nameof(FieldColumn.Name), OF_COPY)),
        [typeof(TaskDependencies)] = Of(),
        [typeof(DependencyView)] = Of((nameof(DependencyView.Name), "DependencyView.TaskId")),
        [typeof(AssigneeTeam)] = Of((nameof(AssigneeTeam.Name), TEAMS)),
        [typeof(WorkReviewView)] = Of(),
        [typeof(ReviewProgress)] = Of(),
        [typeof(TriageRights)] = Of(),
        [typeof(DeliverableView)] = Of((nameof(DeliverableView.Name), OF_COPY), (nameof(DeliverableView.Link), OF_COPY)),
        [typeof(ReviewerView)] = Of(),
        [typeof(StalledRequest)] = Of(),
        [typeof(ReviewRoundView)] = Of((nameof(ReviewRoundView.Note), OF_COPY)),
        [typeof(ReviewDeclineView)] = Of((nameof(ReviewDeclineView.Reason), OF_COPY)),
        [typeof(VerdictNames)] = Of((nameof(VerdictNames.Approve), OF_COPY), (nameof(VerdictNames.RequestChanges), OF_COPY), (nameof(VerdictNames.Reject), OF_COPY)),
        [typeof(VerdictView)] = Of((nameof(VerdictView.CommentHtml), MENTIONS)),
        [typeof(GitHubReviewView)] = Of((nameof(GitHubReviewView.Login), OF_COPY)),
        [typeof(PullRequestView)] = Of((nameof(PullRequestView.Url), OF_COPY), (nameof(PullRequestView.Repository), OF_COPY), (nameof(PullRequestView.Title), OF_COPY), (nameof(PullRequestView.RequestedNames), OF_COPY),
            (nameof(PullRequestView.OpenedBy), OF_COPY), (nameof(PullRequestView.SourceBranch), OF_COPY), (nameof(PullRequestView.TargetBranch), OF_COPY)),
        [typeof(PullRequestSize)] = Of(),
        [typeof(DeliverableKindSummary)] = Of((nameof(DeliverableKindSummary.Name), OF_COPY), (nameof(DeliverableKindSummary.LinkHost), OF_COPY)),
        [typeof(ExpectedDeliverablesView)] = Of(),
        [typeof(ExpectedDeliverableView)] = Of((nameof(ExpectedDeliverableView.Name), OF_COPY), (nameof(ExpectedDeliverableView.Note), OF_COPY), (nameof(ExpectedDeliverableView.NotNeededReason), OF_COPY)),
        [typeof(ExpectedDeliverableName)] = Of((nameof(ExpectedDeliverableName.Name), OF_COPY)),
        [typeof(ExpectedDeliverableValues)] = Of((nameof(ExpectedDeliverableValues.Name), OF_COPY), (nameof(ExpectedDeliverableValues.Note), OF_COPY)),
        [typeof(ExpectedApproverView)] = Of((nameof(ExpectedApproverView.Name), $"{PEOPLE} {TEAMS}"), (nameof(ExpectedApproverView.Email), PEOPLE)),
        [typeof(ExpectedApprover)] = Of(),
        [typeof(ExpectedProgress)] = Of(),
        [typeof(ExpectedRights)] = Of(),
        [typeof(HandedOverView)] = Of((nameof(HandedOverView.Link), OF_COPY)),
        [typeof(ReviewDue)] = Of(),
        [typeof(DecisionRequestView)] = Of((nameof(DecisionRequestView.TypeName), OF_COPY)),
        [typeof(DecisionRoundView)] = Of((nameof(DecisionRoundView.Question), OF_COPY), (nameof(DecisionRoundView.Context), MARKDOWN), (nameof(DecisionRoundView.ContextHtml), MENTIONS), (nameof(DecisionRoundView.AnswerHtml), MENTIONS)),
        [typeof(DecisionOptionView)] = Of((nameof(DecisionOptionView.Name), OF_COPY), (nameof(DecisionOptionView.TradeOff), OF_COPY)),
        [typeof(DecisionNames)] = Of((nameof(DecisionNames.RevisionAsked), OF_COPY), (nameof(DecisionNames.Declined), OF_COPY)),
        [typeof(SupersedingDecisionView)] = Of((nameof(SupersedingDecisionView.What), "SupersedingDecisionView.ProjectId")),
        [typeof(AttachmentView)] = Of((nameof(AttachmentView.Name), OF_COPY), (nameof(AttachmentView.Url), OF_COPY), (nameof(AttachmentView.Address), OF_COPY), (nameof(AttachmentView.SmallCopyAddress), OF_COPY)),
        [typeof(DuePauseView)] = Of((nameof(DuePauseView.GitHubNames), OF_COPY)),
        [typeof(RelatedTasksView)] = Of(),
        [typeof(RelatedTaskView)] = Of((nameof(RelatedTaskView.Name), "RelatedTaskView.Id"), (nameof(RelatedTaskView.StatusName), "RelatedTaskView.Id")),
        [typeof(RepeatView)] = Of(),
        [typeof(RepeatPattern)] = Of(),
        [typeof(AppreciationsView)] = Of(),
        [typeof(AppreciationView)] = Of((nameof(AppreciationView.Name), PEOPLE), (nameof(AppreciationView.ThankedName), PEOPLE)),
        [typeof(TeamChoice)] = Of((nameof(TeamChoice.Name), TEAMS)),
        [typeof(CommentView)] = Of((nameof(CommentView.BodyHtml), MENTIONS), (nameof(CommentView.Markdown), MARKDOWN)),
        [typeof(LatestTaskActivity<ActivityView>)] = Of(),
        [typeof(ActivityPage<ActivityView>)] = Of(),
        [typeof(ActivityView)] = Of((nameof(ActivityView.From), "ActivityView.ProjectId or RelatedTaskId, or something of the task itself."), (nameof(ActivityView.To), "ActivityView.ProjectId or RelatedTaskId, or something of the task itself."), (nameof(ActivityView.Reason), "ActivityView.ReasonTaskId, or what somebody wrote on the task itself."), (nameof(ActivityView.Replaced), OF_COPY)),
        [typeof(RecordedDecisionSummary)] = Of((nameof(RecordedDecisionSummary.What), "RecordedDecisionSummary.ProjectId for a task; the project itself otherwise.")),
        [typeof(RecordedDecisionTaskView)] = Of((nameof(RecordedDecisionTaskView.Name), "RecordedDecisionTaskView.Id")),
        [typeof(ProjectOverview)] = Of((nameof(ProjectOverview.Description), MARKDOWN), (nameof(ProjectOverview.DescriptionHtml), MENTIONS)),
        [typeof(ProjectMemberSummary)] = Of((nameof(ProjectMemberSummary.Name), PEOPLE)),
        [typeof(OverviewCounts)] = Of(),
        [typeof(ProjectActivityView)] = Of((nameof(ProjectActivityView.FromLabelOrName), OF_COPY), (nameof(ProjectActivityView.ToLabelOrName), OF_COPY)),
        [typeof(ProjectDecisionEntry)] = Of((nameof(ProjectDecisionEntry.Key), "Holds no name.")),
        [typeof(ProjectDecision)] = Of((nameof(ProjectDecision.TaskName), "ProjectDecision.TaskId"), (nameof(ProjectDecision.Question), "ProjectDecision.TaskId")),
        [typeof(DecisionResult)] = Of((nameof(DecisionResult.Picked), "ProjectDecision.TaskId"), (nameof(DecisionResult.Words), MENTIONS)),
        [typeof(ProjectMilestones)] = Of(),
        [typeof(MilestoneProgress)] = Of(),
        [typeof(MilestoneView)] = Of((nameof(MilestoneView.Name), "MilestoneView.TaskId")),
        [typeof(ProjectRoleView)] = Of((nameof(ProjectRoleView.Label), OF_COPY)),
        [typeof(ProjectHeadline)] = Of(),
        [typeof(BacklogHealth)] = Of(),
        [typeof(OldestOpenTask)] = Of((nameof(OldestOpenTask.Name), "OldestOpenTask.TaskId")),
        [typeof(PortfolioSummary)] = Of((nameof(PortfolioSummary.Name), NOT_CHECKED), (nameof(PortfolioSummary.TeamName), TEAMS)),
        [typeof(GoalRow)] = Of(),
        [typeof(GoalSummary)] = Of((nameof(GoalSummary.Name), NOT_CHECKED), (nameof(GoalSummary.TeamName), TEAMS)),
        [typeof(GoalPeriod)] = Of(),
        [typeof(GoalYear)] = Of(),
        [typeof(GoalStanding)] = Of(),
        [typeof(GoalMeasure)] = Of((nameof(GoalMeasure.Unit), NOT_CHECKED)),
        [typeof(SectionProgress)] = Of((nameof(SectionProgress.Name), OF_COPY)),
        [typeof(ProjectDetail)] = Of((nameof(ProjectDetail.Name), OF_COPY), (nameof(ProjectDetail.TeamName), TEAMS), (nameof(ProjectDetail.ParentNames), NOT_CHECKED)),
        [typeof(GroupField)] = Of((nameof(GroupField.Name), OF_COPY)),
        [typeof(ProjectDates)] = Of(),
        [typeof(ProjectDependencies)] = Of((nameof(ProjectDependencies.OutsideProjectNames), NOT_CHECKED)),
        [typeof(DependencyLine)] = Of(),
        [typeof(TaskDateRights)] = Of((nameof(TaskDateRights.TeamName), TEAMS)),
        [typeof(TaskDateStakes)] = Of(),
        [typeof(ParentTask)] = Of(),
        [typeof(StatusUpdateList)] = Of(),
        [typeof(StatusUpdateView)] = Of((nameof(StatusUpdateView.CurrentProgress), MARKDOWN), (nameof(StatusUpdateView.CurrentProgressHtml), MENTIONS), (nameof(StatusUpdateView.NextSteps), MARKDOWN), (nameof(StatusUpdateView.NextStepsHtml), MENTIONS)),
        [typeof(StatusUpdateSummary)] = Of((nameof(StatusUpdateSummary.Title), OF_COPY)),
        [typeof(ProgressSnapshot)] = Of(),
        [typeof(TaskTotals)] = Of(),
        [typeof(PortfolioRollup)] = Of(),
    });

    [Fact]
    public void Every_text_in_a_stored_answer_has_an_id_that_is_checked_or_may_be_read_by_everybody()
    {
        IReadOnlyList<Type> answers = AnswersOf(NamedItems.NAMED.Keys);

        Assert.Equal(NamedItems.NAMED.Count, answers.Count);
        IReadOnlyList<string> gaps = COVER.FindGaps(answers);
        Assert.True(gaps.Count == 0, string.Join(Environment.NewLine, gaps));
    }

    [Fact]
    public void A_text_or_a_type_nobody_listed_is_told_with_what_to_do()
    {
        object row = new { Id = 1, Name = "Ink", PortfolioName = "Board", Parts = new[] { new { Labels = new[] { "Urgent" } } } };
        NameCover cover = new(new Dictionary<Type, IReadOnlyDictionary<string, string>> { [row.GetType()] = Of(("Name", "The id of the row.")) });

        IReadOnlyList<string> gaps = cover.FindGaps([row.GetType()]);

        Assert.Collection(gaps,
            gap => Assert.Contains(".PortfolioName is a text this device stores.", gap, StringComparison.Ordinal),
            gap => Assert.Contains(" is new in an answer this device stores.", gap, StringComparison.Ordinal),
            gap => Assert.Contains(".Labels is a text this device stores.", gap, StringComparison.Ordinal));
        Assert.Contains("record that id in NamedItems", gaps[0], StringComparison.Ordinal);
    }

    /// <summary>What the reads of <paramref name="routes" /> answer.</summary>
    private static IReadOnlyList<Type> AnswersOf(IEnumerable<string> routes) =>
        typeof(IMyWorkService).Assembly.GetTypes().Where(type => type.GetCustomAttribute<RemoteServiceAttribute>() is not null).SelectMany(type => type.GetMethods())
            .Where(method => routes.Contains(RemoteRoutes.RouteOf(method.DeclaringType!.Name, method.Name))).Select(method => method.ReturnType.GetGenericArguments()[0]).ToList();

    private static IReadOnlyDictionary<string, string> Of(params (string Property, string Reason)[] reasons) => reasons.ToDictionary(reason => reason.Property, reason => reason.Reason);
}
