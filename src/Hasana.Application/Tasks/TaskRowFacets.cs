namespace Hasana.Application.Tasks;

/// <summary>The Tags and Custom field values a list shows of a task: the Tags its reader sees on it, by name, and its values for the fields asked for. Two are equal when they hold the same in the same order.</summary>
public sealed record TaskRowFacets(IReadOnlyList<TagSummary> Tags, IReadOnlyList<TaskRowValue> Values)
{
    /// <summary>No Tag and no value.</summary>
    public static readonly TaskRowFacets NONE = new([], []);

    /// <summary>The value for the field with <paramref name="fieldId" />; null when the task has none.</summary>
    public TaskRowValue? ValueOf(long fieldId) => Values.FirstOrDefault(value => value.FieldId == fieldId);

    /// <summary>These with what differs between <paramref name="before" /> and <paramref name="after" />, the task as its pane showed it.</summary>
    public TaskRowFacets Following(TaskDetail before, TaskDetail after)
    {
        IReadOnlyList<TagSummary> tags = before.Tags.SequenceEqual(after.Tags) ? Tags : after.Tags;
        List<TaskRowValue> held = before.Fields.Select(TaskRowValue.From).ToList();
        List<TaskRowValue> changed = after.Fields.Select(TaskRowValue.From).Except(held).ToList();
        return new TaskRowFacets(tags, changed.Count == 0 ? Values : [.. Values.ExceptBy(changed.Select(value => value.FieldId), value => value.FieldId), .. changed]);
    }

    public bool Equals(TaskRowFacets? other) => other is not null && Tags.SequenceEqual(other.Tags) && Values.SequenceEqual(other.Values);

    public override int GetHashCode() => HashCode.Combine(Tags.Count, Values.Count);
}
