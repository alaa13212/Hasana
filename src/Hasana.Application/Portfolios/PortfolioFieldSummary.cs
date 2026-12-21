using Hasana.Application.Tasks;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Portfolios;

/// <summary>A Portfolio field, with the options of a Dropdown in the order they are offered.</summary>
public sealed record PortfolioFieldSummary(long Id, string Name, CustomFieldKind Kind, IReadOnlyList<CustomFieldOptionSummary> Options) : IFieldSummary
{
    /// <summary>The summary of <paramref name="field" />, which needs its options loaded in order.</summary>
    public static PortfolioFieldSummary From(PortfolioField field) => new(field.Id, field.Name, field.Kind, field.Options.Select(CustomFieldOptionSummary.From).ToList());
}
