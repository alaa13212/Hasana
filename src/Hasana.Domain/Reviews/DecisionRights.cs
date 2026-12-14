namespace Hasana.Domain.Reviews;

/// <summary>What a person may do on a Decision request.</summary>
public readonly record struct DecisionRights(
    bool IsDecider,
    bool CanAnswer,
    bool CanChange,
    bool CanAskAgain,
    bool CanWithdraw,
    bool CanAttach);
