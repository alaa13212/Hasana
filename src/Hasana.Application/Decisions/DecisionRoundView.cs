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
    DecisionNames? Names = null);
