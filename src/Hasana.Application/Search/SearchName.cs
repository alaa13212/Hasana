using Hasana.Application.Filtering;
using Hasana.Application.Rules;

namespace Hasana.Application.Search;

/// <summary>The name of the person, team, project, portfolio, section, tag, task or Form a search points at; <c>Name</c> is null when it is gone or the asker may not read it.</summary>
/// <param name="Type">What is named: a person, team, project, portfolio, section, tag, task or Form.</param>
public sealed record SearchName(FilterValueType Type, long Id, string? Name)
{
    /// <summary>The names of the things of <paramref name="type" /> that <paramref name="wanted" /> asks for, in its order.</summary>
    public static IEnumerable<SearchName> ListOf(FilterValueType type, SearchNameReadout wanted) =>
        wanted.Ids.Select(id => new SearchName(type, id, wanted.Found.GetValueOrDefault(id)));

    /// <summary>The name of <paramref name="section" />.</summary>
    public static SearchName Of(RuleSection section) => new(FilterValueType.Section, section.Id, section.Name);

    /// <summary>The name of <paramref name="form" />, a Form.</summary>
    public static SearchName OfForm(FilterChoice form) => new(FilterValueType.Form, form.Id, form.Name);

    /// <summary>The same thing under <paramref name="name" />.</summary>
    public SearchName Named(string? name) => this with { Name = name };
}

/// <summary>The ids to name, and the names found for them by id.</summary>
public readonly record struct SearchNameReadout(IReadOnlyList<long> Ids, IReadOnlyDictionary<long, string> Found);
