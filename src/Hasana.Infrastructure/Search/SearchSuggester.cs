using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Domain.Search;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Search;

/// <summary>Finds the people, teams, projects, sections and tags a typed operator value may mean, among those the searcher may read.</summary>
internal sealed class SearchSuggester(HasanaDbContext db)
{
    /// <summary>At most <see cref="SearchSuggestForm.MAX_COUNT" /> things the typed text of <paramref name="form" /> may name, in name order.</summary>
    public async Task<IReadOnlyList<SearchSuggestion>> SuggestAsync(SearchSuggestForm form, ReadScope scope, CancellationToken cancellationToken)
    {
        IReadOnlyList<SearchTerm> terms = SearchFolding.Terms(form.Text);
        string typed = form.Text.Trim().ToLowerInvariant();
        int take = SearchSuggestForm.MAX_COUNT;
        return SearchOperators.NamedTypeOf(form.Operator) switch
        {
            FilterValueType.Person => await db.People.Where(person => person.DeactivatedAt == null).MatchingAll(person => person.SearchText, terms)
                .OrderBy(person => person.Name).ThenBy(person => person.Id).Take(take)
                .Select(person => new SearchSuggestion(person.Id, person.Name, person.Email)).ToListAsync(cancellationToken),
            FilterValueType.Team => await db.Teams.MatchingAll(team => team.SearchText, terms)
                .OrderBy(team => team.Name).ThenBy(team => team.Id).Take(take)
                .Select(team => new SearchSuggestion(team.Id, team.Name, null)).ToListAsync(cancellationToken),
            FilterValueType.Project => await db.Projects.Where(scope.Projects).MatchingAll(project => project.SearchText, terms)
                .OrderBy(project => project.Name).ThenBy(project => project.Id).Take(take)
                .Select(project => new SearchSuggestion(project.Id, project.Name, null)).ToListAsync(cancellationToken),
            FilterValueType.Section => await SectionsAsync(new NameAsk(typed, form.ProjectId, scope), cancellationToken),
            FilterValueType.Tag => await TagsAsync(new NameAsk(typed, form.ProjectId, scope), cancellationToken),
            _ => [],
        };
    }

    private async Task<IReadOnlyList<SearchSuggestion>> SectionsAsync(NameAsk ask, CancellationToken cancellationToken)
    {
        IQueryable<long> readable = ReadableProjects(ask.Scope, ask.ProjectId);
        return await db.Sections.Where(section => readable.Contains(section.ProjectId) && section.Name.ToLower().Contains(ask.Typed))
            .OrderBy(section => section.Name).ThenBy(section => section.Id).Take(SearchSuggestForm.MAX_COUNT)
            .Select(section => new SearchSuggestion(section.Id, section.Name, section.Project.Name)).ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<SearchSuggestion>> TagsAsync(NameAsk ask, CancellationToken cancellationToken)
    {
        IQueryable<long> readable = ReadableProjects(ask.Scope, ask.ProjectId);
        return await db.Tags.Where(tag => tag.Name.ToLower().Contains(ask.Typed) && tag.Listings.Any(listing => readable.Contains(listing.ProjectId)))
            .OrderBy(tag => tag.Name).ThenBy(tag => tag.Id).Take(SearchSuggestForm.MAX_COUNT)
            .Select(tag => new SearchSuggestion(tag.Id, tag.Name, null)).ToListAsync(cancellationToken);
    }

    private IQueryable<long> ReadableProjects(ReadScope scope, long? projectId) =>
        db.Projects.Where(scope.Projects).Where(project => projectId == null || project.Id == projectId).Select(project => project.Id);

    /// <summary>What a suggestion of sections or tags asks: the typed words, the project to look in or null for every one, and what the asker may read.</summary>
    private readonly record struct NameAsk(string Typed, long? ProjectId, ReadScope Scope);
}
