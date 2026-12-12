using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>What is said of one option of a Decision request: its name and its trade-off.</summary>
public sealed class DecisionOptionForm
{
    [NotBlank(Refusal.MissingOptionName)]
    [MaxTextLength(Refusal.OptionNameTooLong, DecisionOption.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    [MaxTextLength(Refusal.TradeOffTooLong, DecisionOption.MAX_TRADE_OFF_LENGTH)]
    public string TradeOff { get; set; } = string.Empty;
}
