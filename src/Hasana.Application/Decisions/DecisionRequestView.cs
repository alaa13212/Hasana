using Hasana.Application.Reviews;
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
            SupersedingDecisionView.From(decision, reading.ReadableProjectIds));
    }

    /// <summary>The view of what <paramref name="form" /> asks for the first time, before it has an id, with what <paramref name="asking" /> holds.</summary>
    public static DecisionRequestView Asked(DecisionRequestForm form, UnsentDecisionRequest asking) =>
        new(0, 0, form.IsRequired, IsWaiting: true, IsOpen: true, IsDecided: false, [DecisionRoundView.Asked(form, asking)]);
}
