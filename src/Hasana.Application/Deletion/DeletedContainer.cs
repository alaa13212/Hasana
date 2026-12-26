namespace Hasana.Application.Deletion;

/// <summary>The deleted comment, task, project or project template that has to be restored before the item inside it can be.</summary>
public sealed record DeletedContainer(DeletedKind Kind, string Name);
