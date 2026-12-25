namespace Hasana.Domain.Comments;

/// <summary>The task, project or goal a description is of, by its id.</summary>
public readonly record struct DescribedItem(DescribedKind Kind, long Id);
