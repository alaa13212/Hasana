using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Domain.Inbox;

namespace Hasana.Server.Client.Components;

/// <summary>What waits for the person: their My Tasks and the Intakes they triage.</summary>
public sealed record WaitingWork(MyTasks Tasks, IReadOnlyList<IntakeGroup> Intakes)
{
    /// <summary>Nothing waiting.</summary>
    public static readonly WaitingWork NONE = new(new MyTasks([], [], []), []);

    private static readonly InboxItemStanding SETTLED = new(IsSettled: true);

    /// <summary>Where <paramref name="item" /> stands by the person's work; nothing for an item that asks nothing of them.</summary>
    public InboxItemStanding StandingOf(InboxItemView item) => item.Kind switch
    {
        NoticeKind.ReviewRequested or NoticeKind.ReviewDueSoon or NoticeKind.ReviewLate => OfAnswer(RowOf(item), OwedKind.Review),
        NoticeKind.DecisionRequested or NoticeKind.DecisionDueSoon or NoticeKind.DecisionLate => OfAnswer(RowOf(item), OwedKind.Decision),
        NoticeKind.TeamReviewRequested or NoticeKind.TeamReviewDueSoon or NoticeKind.TeamReviewLate => OfAnswer(RowOf(item), OwedKind.Review) with { IsSettled = false },
        NoticeKind.TeamDecisionRequested or NoticeKind.TeamDecisionDueSoon or NoticeKind.TeamDecisionLate => OfAnswer(RowOf(item), OwedKind.Decision) with { IsSettled = false },
        NoticeKind.Assigned => RowOf(item) is { IsAssigned: true } row ? new InboxItemStanding(row.Task.IsPaused ? null : row.Task.DueDate) : SETTLED,
        NoticeKind.LandedInIntake or NoticeKind.TriageTargetPassed => Intakes.SelectMany(group => group.Tasks).FirstOrDefault(row => row.Id == item.TaskId) is { } waiting
            ? new InboxItemStanding(waiting.RequestedDate, IsRequestedDate: true)
            : SETTLED,
        _ => default,
    };

    private MyTaskRow? RowOf(InboxItemView item) =>
        Tasks.YourMove.Concat((Tasks.Sections ?? []).SelectMany(section => section.Tasks)).Concat(Tasks.WaitingOnOthers).FirstOrDefault(row => row.Task.Id == item.TaskId);

    /// <summary>Where an answer of <paramref name="kind" /> stands: unknown while the row tells of the other kind, which the person owes sooner.</summary>
    private static InboxItemStanding OfAnswer(MyTaskRow? row, OwedKind kind)
    {
        if (row?.Owed is not { } owed)
            return SETTLED;

        return owed == kind ? new InboxItemStanding(row.AnswerDue) : default;
    }
}
