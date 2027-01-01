using Hasana.Application.Filtering;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>A field the builder offers: a built-in one, or a Custom field by name and kind.</summary>
public sealed record FilterFieldOption(FilterField Field, string? CustomName = null, CustomFieldKind? CustomKind = null)
{
    /// <summary>What tells the field from the others.</summary>
    public string Key => Field == FilterField.CustomField ? $"{Field}-{CustomKind}-{CustomName}" : Field.ToString();

    /// <summary>The field <paramref name="condition" /> is on.</summary>
    public static FilterFieldOption Of(FilterCondition condition) =>
        condition.Field == FilterField.CustomField ? new(FilterField.CustomField, condition.CustomName, condition.CustomKind) : new(condition.Field);

    /// <summary>Whether <paramref name="condition" /> is on the field, the case of a Custom field's name ignored.</summary>
    public bool IsOf(FilterCondition condition) =>
        Field == condition.Field && (Field != FilterField.CustomField || (CustomKind == condition.CustomKind && string.Equals(CustomName, condition.CustomName, StringComparison.OrdinalIgnoreCase)));

    /// <summary>A new condition on the field, compared the default way, with no value yet.</summary>
    public FilterCondition ToCondition()
    {
        FilterCondition condition = new() { Field = Field, CustomName = CustomName, CustomKind = CustomKind };
        condition.Operator = FilterFields.OperatorsOf(condition)[0];
        return condition;
    }
}
