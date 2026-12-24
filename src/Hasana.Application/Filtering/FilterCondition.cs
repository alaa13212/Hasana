using System.Globalization;
using System.Text.Json.Serialization;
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

    /// <summary>The ids, enum names, option names, words or number compared with, none for a flag; <see cref="FilterValues.ME" /> stands for the reader.</summary>
    public List<string> Values { get; set; } = new();

    /// <summary>The day or period compared with, for a date.</summary>
    public FilterDate? Date { get; set; }

    /// <summary>Whether a flag is asked not to be set.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsNo { get; set; }

    /// <summary>
    ///     Whether the condition names something that is gone, so it narrows nothing and shows as unavailable until the filter is saved again.
    ///     The server works it out each time it reads a saved filter or runs one; a page address never holds it and a request's value is replaced.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsUnavailable { get; set; }

    /// <summary>The number compared with; null while none is written.</summary>
    public decimal? Number() =>
        decimal.TryParse(Values.FirstOrDefault(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal number)
            ? Math.Clamp(number, int.MinValue, int.MaxValue)
            : null;

    /// <summary>The ids the values name, <see cref="FilterValues.ME" /> and what is no id left out.</summary>
    public List<long> NamedIds() => Values.Where(value => value != FilterValues.ME).Select(value => long.TryParse(value, out long id) ? (long?)id : null).OfType<long>().ToList();

    /// <summary>The values as names of <typeparamref name="T" />.</summary>
    public List<T> Named<T>() where T : struct, Enum => Values.Select(Enum.Parse<T>).ToList();

    /// <summary>A condition like this one that can be changed on its own.</summary>
    public FilterCondition Copy()
    {
        FilterCondition copy = (FilterCondition)MemberwiseClone();
        copy.Values = [.. Values];
        return copy;
    }

    /// <summary>This condition compared by <paramref name="filterOperator" /> instead.</summary>
    public FilterCondition With(FilterOperator filterOperator)
    {
        FilterCondition copy = (FilterCondition)MemberwiseClone();
        copy.Operator = filterOperator;
        return copy;
    }
}
