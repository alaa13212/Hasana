using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.SavedSearches;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.SavedSearches;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.SavedSearches;

internal sealed class SavedSearchService(HasanaDbContext db, ICurrentSession session) : ISavedSearchService
{
    public async Task<IReadOnlyList<SavedSearchListing>> GetSavedSearchesAsync(CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        if (session.IsAgent)
            return [];

        List<SavedSearch> own = await db.SavedSearches.AsNoTracking().Where(search => search.OwnerId == personId)
            .OrderBy(search => search.Position).ThenBy(search => search.Id).ToListAsync(cancellationToken);
        return own.Select(SavedSearchListing.From).ToList();
    }

    public async Task<FoundSavedSearch> GetSavedSearchAsync(long savedSearchId, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        SavedSearch? found = session.IsAgent ? null : await db.SavedSearches.AsNoTracking().SingleOrDefaultAsync(search => search.Id == savedSearchId, cancellationToken);
        return new FoundSavedSearch(found is null ? null : SavedSearchSummary.From(found, personId));
    }

    public async Task<long> SaveSearchAsync(NewSavedSearchForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        RefusalRules.Enforce(form.Content);
        long personId = RequireOwner();
        FilterRules.Enforce(form.Content.Where);
        RequireSearchable(form.Content);
        SavedSearch? added = null;
        await db.ChangeHoldingPersonAsync(personId, async () =>
        {
            int place = await db.SavedSearches.Where(search => search.OwnerId == personId).NextPlaceAsync(cancellationToken);
            added = new SavedSearch { OwnerId = personId, Name = form.Name.Trim(), Position = place };
            Fill(added, form.Content);
            db.SavedSearches.Add(added);
            await db.SaveChangesAsync(cancellationToken);
        });
        return added!.Id;
    }

    public Task ChangeSavedSearchAsync(ChangeSavedSearchForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form.Content);
        RequireOwner();
        FilterRules.Enforce(form.Content.Where);
        RequireSearchable(form.Content);
        return ChangeOwnAsync(form.SavedSearchId, async search =>
        {
            Fill(search, form.Content);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    public Task RenameSavedSearchAsync(RenameSavedSearchForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        RequireOwner();
        return ChangeOwnAsync(form.SavedSearchId, async search =>
        {
            search.Name = form.Name.Trim();
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    public Task MoveSavedSearchAsync(MoveSavedSearchForm form, CancellationToken cancellationToken)
    {
        RequireOwner();
        return ChangeOwnAsync(form.SavedSearchId, async search =>
        {
            List<SavedSearch> own = await db.SavedSearches.Where(other => other.OwnerId == search.OwnerId).OrderBy(other => other.Position).ThenBy(other => other.Id).ToListAsync(cancellationToken);
            int from = own.FindIndex(other => other.Id == search.Id);
            int to = (int)Math.Clamp((long)from + form.Places, 0, own.Count - 1);
            own.RemoveAt(from);
            own.Insert(to, search);
            for (int index = 0; index < own.Count; index++)
                own[index].Position = index + 1;

            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    public Task DeleteSavedSearchAsync(long savedSearchId, CancellationToken cancellationToken)
    {
        RequireOwner();
        return ChangeOwnAsync(savedSearchId, async search =>
        {
            db.SavedSearches.Remove(search);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    private static void Fill(SavedSearch search, SavedSearchContent content)
    {
        search.Text = content.Text;
        search.FilterText = FilterAddress.Write(content.Where);
        search.ScopeText = content.Scope?.Write();
    }

    private static void RequireSearchable(SavedSearchContent content)
    {
        if (!content.ToQuery().IsSearchable)
            throw new RefusedException(Refusal.EmptySavedSearch);
    }

    private long RequireOwner() =>
        session.IsAgent ? throw new RefusedException(Refusal.UnknownSavedSearch) : session.RequirePersonId();

    private Task ChangeOwnAsync(long savedSearchId, Func<SavedSearch, Task> change, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            SavedSearch search = await db.SavedSearches.SingleOrDefaultAsync(other => other.Id == savedSearchId && other.OwnerId == personId, cancellationToken)
                                 ?? throw new RefusedException(Refusal.UnknownSavedSearch);
            await change(search);
        });
    }
}
