namespace Hasana.Application.Search;

/// <summary>The text of each parameter of a search address; null for one the address lacks.</summary>
public readonly record struct SearchAddressParts(string? Text, string? Filter, string? Scope, string? Kind, string? Report = null);
