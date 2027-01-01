using Hasana.Application.Projects;

namespace Hasana.Application.Filtering;

/// <summary>Which values of one field to count the tasks of, on the page of a project.</summary>
public sealed class ValueCountForm
{
    /// <summary>What the page asks for.</summary>
    public ProjectQuery Page { get; set; } = new();

    /// <summary>A condition on the field.</summary>
    public FilterCondition Field { get; set; } = new();

    /// <summary>The days, periods and spans of a date field to count; empty for every other field.</summary>
    public List<FilterDate> Dates { get; set; } = [];
}
