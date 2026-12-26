using System.Reflection;
using Hasana.Application.AccessRequests;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Likes;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Calendar;
using Hasana.Domain.HomePages;
using Hasana.Domain.Teams;
using Hasana.RemoteService;
using Hasana.Server.Client.Offline;

namespace Hasana.Server.Client.Tests;

/// <summary>That every text in a list stored on a device stands under an id that is checked before the list is kept, or may be read by everybody.</summary>
public sealed class NamedItemsTests
{
    private const string PEOPLE = "Everybody may read the names of people.";
    private const string TEAMS = "Everybody may read the names of teams.";
    private const string OF_TASK = "Shows only with the task, whose id is recorded.";
    private const string INBOX_NULL = "NamedItems answers null for an item that names a goal, portfolio, Rule, Form or crawl.";

    /// <summary>The reason for each text of each type in the lists of <see cref="NamedItems.NAMED" />.</summary>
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
            (nameof(InboxItemView.Asked), OF_TASK)),
        [typeof(ActorSummary)] = Of((nameof(ActorSummary.Name), $"{PEOPLE} {INBOX_NULL}"), (nameof(ActorSummary.Path), INBOX_NULL)),
        [typeof(AccessRequestView)] = Of((nameof(AccessRequestView.Reason), "NamedItems answers null for an item about an Access request.")),
        [typeof(InboxGroupView)] = Of((nameof(InboxGroupView.Text), INBOX_NULL), (nameof(InboxGroupView.Subject), INBOX_NULL)),
        [typeof(InboxItemStanding)] = Of(),
        [typeof(InboxQueueSummary)] = Of(),
        [typeof(IntakeGroup)] = Of((nameof(IntakeGroup.TeamName), TEAMS)),
        [typeof(IntakeRow)] = Of((nameof(IntakeRow.Name), "IntakeRow.Id"), (nameof(IntakeRow.StatusName), OF_TASK)),
        [typeof(ReassignmentRow)] = Of((nameof(ReassignmentRow.Name), "ReassignmentRow.Id"), (nameof(ReassignmentRow.StatusName), OF_TASK)),
        [typeof(MemberLoad)] = Of(),
        [typeof(ProjectSummary)] = Of((nameof(ProjectSummary.Name), "ProjectSummary.Id"), (nameof(ProjectSummary.TeamName), TEAMS)),
        [typeof(ProjectTally)] = Of(),
        [typeof(TeamList)] = Of(),
        [typeof(TeamSummary)] = Of((nameof(TeamSummary.Name), TEAMS)),
        [typeof(TeamRights)] = Of(),
        [typeof(WidgetArrangement)] = Of(),
        [typeof(WidgetPlace)] = Of(),
        [typeof(CalendarSettings)] = Of((nameof(CalendarSettings.TimeZone), "The organisation's, which everybody may read.")),
    });

    [Fact]
    public void Every_text_in_a_stored_list_has_an_id_that_is_checked_or_may_be_read_by_everybody()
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
            gap => Assert.Contains(".PortfolioName is a text this device stores in a list.", gap, StringComparison.Ordinal),
            gap => Assert.Contains(" is new in an answer this device stores as a list.", gap, StringComparison.Ordinal),
            gap => Assert.Contains(".Labels is a text this device stores in a list.", gap, StringComparison.Ordinal));
        Assert.Contains("record that id in NamedItems", gaps[0], StringComparison.Ordinal);
    }

    /// <summary>What the reads of <paramref name="routes" /> answer.</summary>
    private static IReadOnlyList<Type> AnswersOf(IEnumerable<string> routes) =>
        typeof(IMyWorkService).Assembly.GetTypes().Where(type => type.GetCustomAttribute<RemoteServiceAttribute>() is not null).SelectMany(type => type.GetMethods())
            .Where(method => routes.Contains(RemoteRoutes.RouteOf(method.DeclaringType!.Name, method.Name))).Select(method => method.ReturnType.GetGenericArguments()[0]).ToList();

    private static IReadOnlyDictionary<string, string> Of(params (string Property, string Reason)[] reasons) => reasons.ToDictionary(reason => reason.Property, reason => reason.Reason);
}
