using Hasana.Application.Extensions;
using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A verdict as the pane shows it.</summary>
/// <param name="IsStale">Whether it is an Approve given before the round's attachments last changed.</param>
/// <param name="IsByAgent">Whether the reviewer's agent gave it for them.</param>
public sealed record VerdictView(PersonSummary Reviewer, Verdict Verdict, string CommentHtml, DateTimeOffset At, bool IsStale = false, bool IsByAgent = false)
{
    /// <summary>Whether its reviewer gave another in its place.</summary>
    public bool IsReplaced { get; init; }

    /// <summary>Whether it took the place of one its reviewer gave before on the same round.</summary>
    public bool IsChange { get; init; }

    /// <summary>Whether it is an Approve or objection that was not replaced.</summary>
    public bool IsAnswer => !IsReplaced && Verdict != Verdict.Comment;

    /// <summary>Whether it asks for changes or rejects and was not replaced.</summary>
    public bool IsObjection => !IsReplaced && Verdict is (Verdict.RequestChanges or Verdict.Reject);

    /// <summary>The reviewer, named as their agent where that gave it.</summary>
    public PersonSummary GivenBy => IsByAgent ? Reviewer.AsAgent() : Reviewer;

    /// <summary>The view of <paramref name="verdict" /> as <paramref name="reading" /> reads it, which needs its reviewer loaded.</summary>
    public static VerdictView From(ReviewVerdict verdict, VerdictReading reading) =>
        new(PersonSummary.From(verdict.Reviewer), verdict.Kind, reading.Texts.HtmlOf(verdict.Comment), verdict.At,
            verdict.Kind == Verdict.Approve && verdict.Revision < reading.Round.Revision, verdict.IsByAgent)
        {
            IsReplaced = verdict.IsReplaced,
            IsChange = verdict.IsChange,
        };

    /// <summary>The verdict once <paramref name="later" /> was given on the same round, which may take its place.</summary>
    public VerdictView Before(VerdictView later) => later.IsChange && Reviewer.Id == later.Reviewer.Id && IsAnswer ? this with { IsReplaced = true } : this;

    /// <summary>The view of what <paramref name="form" /> answers as <paramref name="giving" /> says it is given.</summary>
    public static VerdictView Given(VerdictForm form, VerdictGiving giving) => new(giving.Reviewer, form.Verdict, form.Comment.ToPlainHtml(), giving.At) { IsChange = form.IsChange };
}
