using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>What an Inbox item is about, and whose answer it waits for.</summary>
internal readonly record struct InboxItemConcern(InboxSubject Subject, InboxAnswerer Answerer = InboxAnswerer.Nobody)
{
    /// <summary>What an item of <paramref name="kind" /> is about.</summary>
    public static InboxItemConcern Of(NoticeKind kind) => kind switch
    {
        NoticeKind.ReviewRequested or NoticeKind.ReviewDueSoon or NoticeKind.ReviewLate => new InboxItemConcern(InboxSubject.Review, InboxAnswerer.Reader),
        NoticeKind.TeamReviewRequested or NoticeKind.TeamReviewDueSoon or NoticeKind.TeamReviewLate => new InboxItemConcern(InboxSubject.Review, InboxAnswerer.Team),
        NoticeKind.ReviewLateForAuthor => new InboxItemConcern(InboxSubject.Review, InboxAnswerer.Others),
        NoticeKind.DecisionRequested or NoticeKind.DecisionDueSoon or NoticeKind.DecisionLate => new InboxItemConcern(InboxSubject.Decision, InboxAnswerer.Reader),
        NoticeKind.TeamDecisionRequested or NoticeKind.TeamDecisionDueSoon or NoticeKind.TeamDecisionLate => new InboxItemConcern(InboxSubject.Decision, InboxAnswerer.Team),
        NoticeKind.DecisionLateForAuthor => new InboxItemConcern(InboxSubject.Decision, InboxAnswerer.Others),
        NoticeKind.DecisionMade or NoticeKind.DecisionRevisionAsked or NoticeKind.ProposalDeclined or NoticeKind.DecisionSuperseded
            or NoticeKind.DecisionStandsAgain => new InboxItemConcern(InboxSubject.Decision),
        NoticeKind.Assigned => new InboxItemConcern(InboxSubject.Assignment, InboxAnswerer.Reader),
        NoticeKind.LandedInIntake or NoticeKind.TriageTargetPassed => new InboxItemConcern(InboxSubject.Intake, InboxAnswerer.Team),
        _ => default,
    };
}
