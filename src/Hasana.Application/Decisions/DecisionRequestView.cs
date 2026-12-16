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
    string TypeName = "");
