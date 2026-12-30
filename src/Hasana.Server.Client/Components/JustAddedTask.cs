namespace Hasana.Server.Client.Components;

/// <summary>A task just added to a section, or to none for null.</summary>
public sealed record JustAddedTask(long Id, string Name, long? SectionId);
