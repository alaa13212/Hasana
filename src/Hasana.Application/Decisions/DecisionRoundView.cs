using Hasana.Application.Attachments;
using Hasana.Application.People;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>One asking of a Decision request with what the decider answered, if they did.</summary>
public sealed record DecisionRoundView(
    int Number,
    PersonSummary Author,
    PersonSummary? Decider,
    string Question,
    string Context,
    ReviewDue AnswerDue,
    IReadOnlyList<DecisionOptionView> Options,
    DateTimeOffset AskedAt,
    DecisionOutcome? Outcome = null,
    string Answer = "",
    DateTimeOffset? DecidedAt = null,
    IReadOnlyList<AttachmentView>? Attachments = null,
    TeamSummary? Team = null,
    DecisionNames? Names = null)
{
    /// <summary>The view of <paramref name="round" />, which needs its author, decider, team, options and attachments with whoever added them loaded.</summary>
    public static DecisionRoundView From(DecisionRound round, bool canRemove) =>
        new(round.Number, PersonSummary.From(round.Author), round.Decider is null ? null : PersonSummary.From(round.Decider),
            round.Question, round.Context, round.AnswerDue,
            round.Options.Select(DecisionOptionView.From).ToList(),
            round.AskedAt, round.Outcome, round.Answer, round.DecidedAt, AttachmentView.ListOf(round.Attachments, _ => canRemove),
            round.Team is null ? null : TeamSummary.From(round.Team));
}
