using Hasana.Domain.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>A task's Decision request as its pane shows it: where it stands, every round, and what the caller may do.</summary>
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
    string TypeName = "")
{
    /// <summary>The view of <paramref name="decision" /> as <paramref name="viewer" /> sees it, which needs its rounds loaded as <see cref="DecisionRoundView.From" /> says.</summary>
    public static DecisionRequestView From(DecisionRequest decision, ReviewViewer viewer)
    {
        DecisionRights rights = decision.RightsFor(viewer);
        return new DecisionRequestView(decision.Id, decision.Version, decision.IsRequired, decision.IsWaiting, decision.IsOpen, decision.IsDecided,
            decision.Rounds.Select(round => DecisionRoundView.From(round, rights.CanAttach && round == decision.CurrentRound) with { Names = decision.Outcomes }).ToList(),
            rights.CanAnswer,
            rights.CanChange,
            rights.CanAskAgain,
            rights.CanWithdraw,
            rights.CanAttach,
            rights.CanRoute,
            TypeName: decision.TypeName);
    }
}
