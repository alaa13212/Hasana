namespace Hasana.Application.Agents;

/// <summary>A Portfolio field value an agent sets on the item with <paramref name="ItemId" />, as <c>get_portfolio</c> gives it for each row.</summary>
public sealed record AgentPortfolioFieldChange(long ItemId, long FieldId, string? Text = null, decimal? Number = null, string? Option = null)
    : AgentFieldChange(FieldId, Text, Number, Option);
