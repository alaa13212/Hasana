namespace Hasana.Domain.Projects;

/// <summary>What tasks are ordered by and whether that is reversed, with the id of the Custom field for <see cref="TaskSort.Field" /> and null for any other.</summary>
public readonly record struct TaskOrdering(TaskSort By, bool IsDescending = false, long? FieldId = null)
{
    /// <summary>The section's own order.</summary>
    public static readonly TaskOrdering NONE = new(TaskSort.Position);

    /// <summary>Whether the lowest, first or earliest value comes first.</summary>
    public bool IsRising => IsDescending == (By == TaskSort.PushCount);

    /// <summary>This ordering the other way round.</summary>
    public TaskOrdering Reversed => this with { IsDescending = !IsDescending };

    /// <summary>This ordering without a field where it is by none, or the section's own order when it is by a field and names none.</summary>
    public TaskOrdering Settled => By != TaskSort.Field ? this with { FieldId = null } : FieldId is null ? NONE : this;

    /// <summary>The ordering once the heading of <paramref name="column" /> is pressed: by it, then the other way round, then the section's own order.</summary>
    public TaskOrdering AfterPressing(TaskOrdering column) => !IsBySameAs(column) ? column : IsDescending ? NONE : Reversed;

    /// <summary>Ordering by the value of the field with <paramref name="fieldId" />.</summary>
    public static TaskOrdering ByField(long fieldId, bool isDescending = false) => new(TaskSort.Field, isDescending, fieldId);

    /// <summary>Whether <paramref name="other" /> orders by the same, whichever way round.</summary>
    public bool IsBySameAs(TaskOrdering other) => By == other.By && FieldId == other.FieldId;
}
