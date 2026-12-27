using Hasana.Application.Tasks;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Portfolios;

/// <summary>A Portfolio field, with the options of a Dropdown in the order they are offered.</summary>
public sealed record PortfolioFieldSummary(long Id, string Name, CustomFieldKind Kind, IReadOnlyList<CustomFieldOptionSummary> Options) : IFieldSummary
{
    /// <summary>A field as <paramref name="form" /> makes it, before the server answers.</summary>
    public static PortfolioFieldSummary From(NewFieldFormBase form, long id) => new(id, form.Name.Trim(), form.Kind, CustomFieldOptionSummary.Unsaved(form.OptionNames));

    /// <summary>The field as <paramref name="form" /> changes it.</summary>
    public PortfolioFieldSummary With(EditFieldFormBase form) => this with { Name = form.Name.Trim(), Options = CustomFieldOptionSummary.Unsaved(form.Options) };

    /// <summary>The summary of <paramref name="field" />, which needs its options loaded in order.</summary>
    public static PortfolioFieldSummary From(PortfolioField field) => new(field.Id, field.Name, field.Kind, field.Options.Select(CustomFieldOptionSummary.From).ToList());
}
