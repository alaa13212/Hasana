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
    SupersedingDecisionView? SupersededBy = null);
