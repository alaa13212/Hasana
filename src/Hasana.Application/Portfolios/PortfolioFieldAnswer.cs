using Hasana.Domain.Portfolios;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Portfolios;

/// <summary>The value an item of a portfolio has for one of its Portfolio fields; only the part of the field's kind is set.</summary>
public sealed record PortfolioFieldAnswer(long FieldId, string? Text, decimal? Number, long? OptionId) : IFieldAnswer
{
    /// <summary>The answer <paramref name="value" /> holds.</summary>
    public static PortfolioFieldAnswer From(PortfolioFieldValue value) => new(value.PortfolioFieldId, value.Text, value.Number, value.OptionId);
}
