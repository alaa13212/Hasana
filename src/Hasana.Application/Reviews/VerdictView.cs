using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A verdict as the pane shows it.</summary>
/// <param name="IsStale">Whether it is an Approve given before the round's attachments last changed.</param>
public sealed record VerdictView(PersonSummary Reviewer, Verdict Verdict, string Comment, DateTimeOffset At, bool IsStale = false)
{
    /// <summary>The view of <paramref name="verdict" /> given in <paramref name="round" />, which needs its reviewer loaded.</summary>
    public static VerdictView From(ReviewVerdict verdict, ReviewRound round) =>
        new(PersonSummary.From(verdict.Reviewer), verdict.Kind, verdict.Comment, verdict.At,
            verdict.Kind == Verdict.Approve && verdict.Revision < round.Revision);
}
