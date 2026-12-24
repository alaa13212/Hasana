namespace Hasana.Application.Selections;

/// <summary>A selected task as it is copied: its name and the path of the page that shows it, which starts with a slash.</summary>
public sealed record SelectedTaskLink(long TaskId, string Name, string Path);
