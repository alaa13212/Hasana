using Hasana.Application.Filtering;

namespace Hasana.Application.Search;

/// <summary>The name of the person, team, project, section or tag a search points at; <c>Name</c> is null when it is gone or the asker may not read it.</summary>
/// <param name="Type">What is named: a person, team, project, section or tag.</param>
public sealed record SearchName(FilterValueType Type, long Id, string? Name);
