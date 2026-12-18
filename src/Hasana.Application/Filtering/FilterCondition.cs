using Hasana.Domain.Tasks;

namespace Hasana.Application.Filtering;

/// <summary>One test of a filter: a field, how it is compared and what with.</summary>
public sealed class FilterCondition
{
    public FilterField Field { get; set; }

    public FilterOperator Operator { get; set; }

    /// <summary>The name of the Custom field, for <see cref="FilterField.CustomField" />.</summary>
    public string? CustomName { get; set; }

    /// <summary>The kind of the Custom field, for <see cref="FilterField.CustomField" />.</summary>
    public CustomFieldKind? CustomKind { get; set; }

    /// <summary>The ids, enum names, option names, words or number compared with; <see cref="FilterValues.ME" /> stands for the reader.</summary>
    public List<string> Values { get; set; } = new();

    /// <summary>The day or period compared with, for a date.</summary>
    public FilterDate? Date { get; set; }
}
