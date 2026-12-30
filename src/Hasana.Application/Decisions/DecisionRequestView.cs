using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>A task's Decision request as its pane shows it: where it stands, every round, and what the caller may do.</summary>
/// <param name="IsSuperseded">Whether a Recorded decision supersedes its Decision.</param>
/// <param name="SupersededBy">That Recorded decision, when the caller may read its project; null otherwise.</param>
public sealed record DecisionRequestView(
    long Id,
    int Version,
    bool IsRequired,
    bool IsWaiting,
    bool IsOpen,
    bool IsDecided,
    IReadOnlyList<DecisionRoundView> Rounds,
    bool CanAnswer = false,
    bool CanChange = false,
    bool CanAskAgain = false,
    bool CanWithdraw = false,
    bool CanAttach = false,
    bool CanRoute = false,
    bool IsLate = false,
    string TypeName = "",
    bool IsSuperseded = false,
    SupersedingDecisionView? SupersededBy = null)
{
    /// <summary>Whether it waits for a decider who is deactivated, until somebody else is asked.</summary>
    public bool IsStalled { get; init; }

    /// <summary>Whether the account of the current round's Author is deactivated.</summary>
    public bool IsAuthorDeactivated { get; init; }

    /// <summary>The leads who have the move while it is stalled and its Author is deactivated, by name; none otherwise or when no team has one.</summary>
    public IReadOnlyList<PersonSummary> StallLeads { get; init; } = [];

    /// <summary>Whether asking somebody else is up to the person with <paramref name="personId" /> while it is stalled, provided they may change it: one of <see cref="StallLeads" />, or anybody when there are none.</summary>
    public bool IsStallMoveOf(long? personId) => IsStalled && (StallLeads.Count == 0 || StallLeads.Any(lead => lead.Id == personId));

    /// <summary>The view of <paramref name="decision" /> read with the standing Recorded decisions that supersede it, as <paramref name="reading" /> reads it, which needs its rounds loaded as <see cref="DecisionRoundView.ListOf" /> says.</summary>
    public static DecisionRequestView From(DecisionRequest decision, DecisionReading reading)
    {
        DecisionRights rights = decision.RightsFor(reading.Review.Viewer);
        return new DecisionRequestView(decision.Id, decision.Version, decision.IsRequired, decision.IsWaiting, decision.IsOpen, decision.IsDecided,
            DecisionRoundView.ListOf(decision, new RoundReading(rights.CanAttach, reading.Review.Texts)),
            rights.CanAnswer,
            rights.CanChange,
            rights.CanAskAgain,
            rights.CanWithdraw,
            rights.CanAttach,
            rights.CanRoute,
            !reading.Review.Viewer.IsTaskClosed && decision.IsAnswerLate(reading.Review.Today),
            decision.TypeName,
            decision.SupersededBy.Count > 0,
            SupersedingDecisionView.From(decision, reading.ReadableProjectIds))
        {
            IsStalled = decision.IsStalled && !reading.Review.Viewer.IsTaskClosed,
            IsAuthorDeactivated = decision.CurrentRound.Author.IsDeactivated,
            StallLeads = decision.IsLeftToLeads(reading.Review.Viewer.IsTaskClosed) ? reading.Review.StallLeads : [],
        };
    }

    /// <summary>The view of what <paramref name="form" /> asks for the first time, before it has an id, with what <paramref name="asking" /> holds.</summary>
    public static DecisionRequestView Asked(DecisionRequestForm form, UnsentDecisionRequest asking) =>
        new(0, 0, form.IsRequired, IsWaiting: true, IsOpen: true, IsDecided: false, [DecisionRoundView.Asked(form, asking)]);

    /// <summary>The request once its reader answered it at <paramref name="at" /> as <paramref name="form" /> says.</summary>
    public DecisionRequestView Answered(DecideForm form, DateTimeOffset at)
    {
        bool isDecided = DecisionRound.DECIDING_OUTCOMES.Contains(form.Outcome);
        return WithLast(Rounds[^1].Answered(form, at)) with { IsWaiting = false, IsDecided = isDecided, IsOpen = !isDecided, IsLate = false, IsStalled = false, CanAnswer = false };
    }

    /// <summary>The request with <paramref name="person" /> to decide in place of the team asked to route it.</summary>
    public DecisionRequestView RoutedTo(PersonSummary person) => !CanRoute ? this : WithLast(Rounds[^1].RoutedTo(person)) with { CanRoute = false };

    /// <summary>The request asking what <paramref name="form" /> asks instead, with what <paramref name="asking" /> holds.</summary>
    public DecisionRequestView Changed(DecisionRequestForm form, UnsentDecisionRequest asking) => WithLast(Rounds[^1].Changed(form, asking)) with { IsRequired = form.IsRequired, IsStalled = false };

    /// <summary>The request sent back that asks again what <paramref name="form" /> asks, with what <paramref name="asking" /> holds.</summary>
    public DecisionRequestView AskedAgain(DecisionRequestForm form, UnsentDecisionRequest asking) =>
        !CanAskAgain ? this : this with { IsRequired = form.IsRequired, IsWaiting = true, IsLate = false, Rounds = [.. Rounds, Rounds[^1].Again(form, asking)], CanAskAgain = false };

    /// <summary>The request taken back, which nobody answers.</summary>
    public DecisionRequestView Withdrawn() =>
        this with { IsWaiting = false, IsOpen = false, IsLate = false, IsStalled = false, CanAnswer = false, CanChange = false, CanAskAgain = false, CanWithdraw = false, CanAttach = false, CanRoute = false };

    private DecisionRequestView WithLast(DecisionRoundView round) => this with { Rounds = [.. Rounds.SkipLast(1), round] };
}
