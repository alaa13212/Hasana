namespace Hasana.Server.Client.Selecting;

/// <summary>A section of a <see cref="SelectionPlace" />, by the name it shows; <paramref name="Id" /> is null for the tasks in none.</summary>
public sealed record PlaceSection(long? Id, string Name);
