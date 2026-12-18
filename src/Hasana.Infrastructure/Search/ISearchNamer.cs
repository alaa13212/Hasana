using Hasana.Application.Search;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Search;

/// <summary>Names the people, teams, projects, sections and tags a filter and scope point at, as far as the searcher may read them.</summary>
internal interface ISearchNamer
{
    /// <summary>One <see cref="SearchName" /> for each thing the filter and scope point at; its name is null when it is gone or <paramref name="scope" /> may not read it.</summary>
    Task<SearchNames> NameAsync(SearchNameForm form, ReadScope scope, CancellationToken cancellationToken);
}
