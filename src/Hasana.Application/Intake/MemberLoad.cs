using Hasana.Application.People;

namespace Hasana.Application.Intake;

/// <summary>One team member's current workload across all teams, with reviews waiting on them shown separately.</summary>
public sealed record MemberLoad(
    PersonSummary Member,
    int OpenTasks,
    int DueThisWeek,
    int InReview,
    int ReviewsWaiting);
