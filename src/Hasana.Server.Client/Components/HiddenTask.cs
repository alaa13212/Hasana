namespace Hasana.Server.Client.Components;

/// <summary>A task just added to a section, or to none for null, that the filter does not show.</summary>
public sealed record HiddenTask(long Id, string Name, long? SectionId);
