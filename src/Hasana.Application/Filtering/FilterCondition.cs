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

    /// <summary>The id of the Custom field, for a filter that follows the field when it is renamed; null for one that goes by <see cref="CustomName" />.</summary>
    public long? FieldId { get; set; }

    /// <summary>The ids of the options in <see cref="Values" /> by their name there, for a filter that follows them when they are renamed; null for one that goes by name.</summary>
    public Dictionary<string, long>? OptionIds { get; set; }

    /// <summary>The ids, enum names, option names, words, number or seconds of a duration compared with, empty for a flag; <see cref="FilterValues.ME" /> stands for the reader and <see cref="FilterValues.OfRole" /> for whoever fills a Template role.</summary>
    public List<string> Values { get; set; } = new();

    /// <summary>Whether having none of a <see cref="FilterFieldKind.Choice" /> field, such as no assignee, is one of the values compared with.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasNone { get; set; }

    /// <summary>The day, period or span of days compared with, for a date.</summary>
    public FilterDate? Date { get; set; }

    /// <summary>Whether a flag is asked not to be set.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsNo { get; set; }

    /// <summary>
    ///     Whether the condition names something that is gone or that the reader may not read, so it narrows nothing and shows as unavailable.
    ///     The server works it out each time it reads a saved filter or runs one, and a page that narrows what it has read does so itself; a page address never holds it and a request's value is replaced.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsUnavailable { get; set; }

    /// <summary>The option names in <see cref="Values" /> whose option is gone while the Custom field is there; null for none. The server works it out with <see cref="IsUnavailable" />.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<string>? GoneOptions { get; set; }

    /// <summary>Whether the Custom field itself is gone.</summary>
    [JsonIgnore]
    public bool IsFieldGone => Field == FilterField.CustomField && IsUnavailable && GoneOptions is null;

    /// <summary>Whether the condition is on a Custom field the reader may not know, as <see cref="Hide" /> leaves it.</summary>
    [JsonIgnore]
    public bool IsHidden => Field == FilterField.CustomField && !IsUnavailable && CustomName is null;

    /// <summary>Whether the comparison takes a value and the condition has none, so it narrows nothing.</summary>
    [JsonIgnore]
    public bool IsUnanswered => !FilterFields.IsUnary(Operator) && FilterFields.KindOf(this) switch
    {
        FilterFieldKind.Flag => false,
        FilterFieldKind.Date => Date is null or { IsUnwritten: true },
        _ => Values.Count == 0 && !HasNone,
    };

    /// <summary>The id kept for the option called <paramref name="name" /> in <see cref="Values" />; null for none.</summary>
    public long? OptionIdOf(string name) => OptionIds is { } ids && ids.TryGetValue(name, out long id) ? id : null;

    /// <summary>The number, or the seconds of a duration, compared with; null while none is written.</summary>
    public decimal? Number() =>
        decimal.TryParse(Values.FirstOrDefault(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal number)
            ? Math.Clamp(number, int.MinValue, int.MaxValue)
            : null;

    /// <summary>The ids the values name, <see cref="FilterValues.ME" />, Template roles and what is no id left out.</summary>
    public List<long> NamedIds() => Values.Where(value => value != FilterValues.ME).Select(value => long.TryParse(value, out long id) ? (long?)id : null).OfType<long>().ToList();

    /// <summary>The ids of the Template roles the values name; none where the comparison takes no values.</summary>
    public List<long> NamedRoleIds() => FilterFields.IsUnary(Operator) ? [] : Values.Select(FilterValues.RoleIdOf).OfType<long>().ToList();

    /// <summary>The values as names of <typeparamref name="T" />.</summary>
    public List<T> Named<T>() where T : struct, Enum => Values.Select(Enum.Parse<T>).ToList();

    /// <summary>Takes out everything that tells which Custom field the condition is on and what it asks of it.</summary>
    public void Hide()
    {
        (CustomName, FieldId, OptionIds, GoneOptions, Date) = (null, null, null, null, null);
        HasNone = FilterFields.KindOf(this) == FilterFieldKind.Choice;
        (Operator, IsNo) = (HasNone ? FilterOperator.IsNot : FilterOperator.IsNotEmpty, false);
        Values = new List<string>();
    }

    /// <summary>Whether <paramref name="other" /> is on the same field, whatever it asks of it.</summary>
    public bool IsOnFieldOf(FilterCondition other) =>
        Field == other.Field && CustomKind == other.CustomKind && string.Equals(CustomName, other.CustomName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="other" /> asks the same, whatever the order of its values.</summary>
    public bool AsksSameAs(FilterCondition other) =>
        IsOnFieldOf(other) && Operator == other.Operator && IsNo == other.IsNo && HasNone == other.HasNone && Values.ToHashSet().SetEquals(other.Values)
        && (Date is null ? other.Date is null : other.Date is { } date && Date.IsSameAs(date));

    /// <summary>A condition like this one that can be changed on its own.</summary>
    public FilterCondition Copy()
    {
        FilterCondition copy = (FilterCondition)MemberwiseClone();
        copy.Values = [.. Values];
        copy.OptionIds = OptionIds is null ? null : new Dictionary<string, long>(OptionIds);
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
