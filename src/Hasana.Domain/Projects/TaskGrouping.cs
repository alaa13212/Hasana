namespace Hasana.Domain.Projects;

/// <summary>What tasks are grouped by, with the id of the Custom field for <see cref="TaskGroupBy.Field" /> and null for any other.</summary>
public readonly record struct TaskGrouping(TaskGroupBy By, long? FieldId = null)
{
    /// <summary>No grouping.</summary>
    public static readonly TaskGrouping NONE = new(TaskGroupBy.None);

    /// <summary>Grouping by the Dropdown, Date or Duration field with <paramref name="fieldId" />.</summary>
    public static TaskGrouping ByField(long fieldId) => new(TaskGroupBy.Field, fieldId);

    /// <summary>Grouping by <paramref name="by" />, or by nothing when that is a field and <paramref name="fieldId" /> names none.</summary>
    public static TaskGrouping Of(TaskGroupBy by, long? fieldId) =>
        by != TaskGroupBy.Field ? new TaskGrouping(by) : fieldId is { } id ? ByField(id) : NONE;
}
