namespace Hasana.Application.Import;

/// <summary>A link to an Asana task that a load's failed link step left in <paramref name="Task" />'s description or a comment on it, naming <paramref name="Linked" />.</summary>
public sealed record UnmadeImportLink(ImportedTaskView Task, ImportedTaskView Linked);
