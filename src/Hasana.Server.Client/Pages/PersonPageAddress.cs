namespace Hasana.Server.Client.Pages;

/// <summary>What the address of a person's page names: the person, and the filter as an address writes it, null for none.</summary>
// ReSharper disable once NotAccessedPositionalProperty.Global -- comparing two addresses reads it.
public readonly record struct PersonPageAddress(long PersonId, string? Where);
