using Hasana.Application.Attachments;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>One asking of a Decision request with what the decider answered, if they did.</summary>
public sealed record DecisionRoundView(
    int Number,
    PersonSummary Author,
    PersonSummary? Decider,
    string Question,
    string ContextHtml,
    ReviewDue AnswerDue,
    IReadOnlyList<DecisionOptionView> Options,
    DateTimeOffset AskedAt,
    DecisionOutcome? Outcome = null,
    string AnswerHtml = "",
    DateTimeOffset? DecidedAt = null,
    IReadOnlyList<AttachmentView>? Attachments = null,
    TeamSummary? Team = null,
    DecisionNames? Names = null)
{
    /// <summary>The context as Markdown with its mentions named for editing; empty when the caller may not change the task.</summary>
    public string Context { get; init; } = string.Empty;

    /// <summary>
    ///     The views of every round of <paramref name="decision" />, named as its outcomes are, read as <paramref name="reading" /> says.
    ///     Each round needs its author, decider, team, options and attachments with whoever added them loaded.
    /// </summary>
    public static IReadOnlyList<DecisionRoundView> ListOf(DecisionRequest decision, RoundReading reading) =>
        decision.Rounds.Select(round => new DecisionRoundView(round.Number, PersonSummary.From(round.Author), round.Decider is null ? null : PersonSummary.From(round.Decider),
            round.Question, reading.Texts.HtmlOf(round.Context), round.AnswerDue,
            round.Options.Select(DecisionOptionView.From).ToList(),
            round.AskedAt, round.Outcome, reading.Texts.HtmlOf(round.Answer), round.DecidedAt,
            AttachmentView.ListOf(round.Attachments, _ => reading.CanAttach && round == decision.CurrentRound),
            round.Team is null ? null : TeamSummary.From(round.Team), decision.Outcomes)
        { Context = reading.Texts.MarkdownOf(round.Context) }).ToList();
}
