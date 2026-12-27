using Hasana.Domain.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>An option as the pane shows it.</summary>
public sealed record DecisionOptionView(long Id, string Name, string TradeOff, bool IsChosen = false)
{
    /// <summary>The view of <paramref name="option" />.</summary>
    public static DecisionOptionView From(DecisionOption option) => new(option.Id, option.Name, option.TradeOff, option.IsChosen);

    /// <summary>The view of an option of <paramref name="form" /> at <paramref name="place" />, before it has an id.</summary>
    public static DecisionOptionView Asked(DecisionOptionForm form, int place) => new(place, form.Name, form.TradeOff);

    /// <summary>The option chosen, or not when not <paramref name="isChosen" />.</summary>
    public DecisionOptionView Chosen(bool isChosen) => this with { IsChosen = isChosen };
}
