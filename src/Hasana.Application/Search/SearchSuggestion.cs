namespace Hasana.Application.Search;

/// <summary>A person, team, project, section or tag a typed value may mean; <c>Detail</c> tells apart sections of one name by the project they belong to.</summary>
public sealed record SearchSuggestion(long Id, string Name, string? Detail = null);
