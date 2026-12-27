using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A custom field of a project, with the options of a Dropdown in the order they are offered and whether it is on the project's list.</summary>
public sealed record CustomFieldSummary(long Id, string Name, CustomFieldKind Kind, IReadOnlyList<CustomFieldOptionSummary> Options, bool IsListed = true) : IFieldSummary
{
    /// <summary>A field as <paramref name="form" /> makes it, before the server answers.</summary>
    public static CustomFieldSummary From(NewFieldFormBase form, long id) => new(id, form.Name.Trim(), form.Kind, CustomFieldOptionSummary.Unsaved(form.OptionNames));

    /// <summary>The field like <paramref name="source" />, whose options are not known yet, before the server answers.</summary>
    public static CustomFieldSummary From(CloneableField source, long id) => new(id, source.Name, source.Kind, []);

    /// <summary>The field as <paramref name="form" /> changes it.</summary>
    public CustomFieldSummary With(EditFieldFormBase form) => this with { Name = form.Name.Trim(), Options = CustomFieldOptionSummary.Unsaved(form.Options) };

    /// <summary>The summary once the field is on the project's list, or off it.</summary>
    public CustomFieldSummary Listed(bool isListed) => this with { IsListed = isListed };

    /// <summary>The summary of <paramref name="field" />, which needs its options loaded in order.</summary>
    public static CustomFieldSummary From(CustomField field) => new(field.Id, field.Name, field.Kind, field.Options.Select(CustomFieldOptionSummary.From).ToList(), !field.IsOffList);
}
