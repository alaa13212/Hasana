using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Domain.Search;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Search;

internal sealed class SearchSuggester(HasanaDbContext db) : ISearchSuggester
{
    public async Task<IReadOnlyList<SearchSuggestion>> SuggestAsync(SearchSuggestForm form, ReadScope scope, CancellationToken cancellationToken)
    {
        if (SearchOperators.NamedTypeOf(form.Operator) is not { } type)
            return [];

        if (type == FilterValueType.Task)
            return await SuggestTasksAsync(form, scope, cancellationToken);

        IQueryable<NamedThing> things = db.NamedThings(type, new ThingBounds(scope, form.ProjectId));
        things = type is FilterValueType.Section or FilterValueType.Tag ? things.Where(thing => thing.Name.ToLower().Contains(form.Text.Trim().ToLowerInvariant())) : things.MatchingAll(thing => thing.SearchText, SearchFolding.Terms(form.Text));
        return await things.OrderBy(thing => thing.Name).ThenBy(thing => thing.Id).Take(SearchSuggestForm.MAX_COUNT)
            .Select(thing => new SearchSuggestion(thing.Id, thing.Name, thing.Detail)).ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<SearchSuggestion>> SuggestTasksAsync(SearchSuggestForm form, ReadScope scope, CancellationToken cancellationToken) =>
        await db.Tasks.AsNoTracking().ReadableNamed(scope, form.Text).Where(task => form.ProjectId == null || task.ProjectId == form.ProjectId)
            .OrderBy(task => task.Name).ThenBy(task => task.Id).Take(SearchSuggestForm.MAX_COUNT)
            .Select(task => new SearchSuggestion(task.Id, task.Name, null)).ToListAsync(cancellationToken);
}
