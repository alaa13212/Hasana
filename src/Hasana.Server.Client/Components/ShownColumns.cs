using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>What a List or Board shows of its tasks beside what each always does: their Tags, or not, and the Custom fields that are columns of the List. Two are equal when they show the same.</summary>
public sealed record ShownColumns(bool HasTags, IReadOnlyList<FieldColumn> Fields)
{
    /// <summary>The Tags and no field, as a view shows until somebody chooses.</summary>
    public static readonly ShownColumns TAGS_ALONE = new(true, []);

    public bool Equals(ShownColumns? other) => other is not null && HasTags == other.HasTags && Fields.SequenceEqual(other.Fields);

    public override int GetHashCode() => HashCode.Combine(HasTags, Fields.Count);
}
