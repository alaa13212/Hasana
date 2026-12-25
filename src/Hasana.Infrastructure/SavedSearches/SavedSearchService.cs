using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.SavedSearches;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.SavedSearches;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.SavedSearches;

internal sealed class SavedSearchService(HasanaDbContext db, ICurrentSession session) : ISavedSearchService
{
    public async Task<IReadOnlyList<SavedSearchListing>> GetSavedSearchesAsync(CancellationToken cancellationToken)
    {
        long personId = RequireOwner();
        List<SavedSearch> own = await db.SavedSearches.AsNoTracking().Where(search => search.OwnerId == personId)
            .OrderBy(search => search.Position).ThenBy(search => search.Id).ToListAsync(cancellationToken);
        return own.Select(SavedSearchListing.From).ToList();
    }

    public async Task<FoundSavedSearch> GetSavedSearchAsync(long savedSearchId, CancellationToken cancellationToken)
    {
        long personId = RequireOwner();
        SavedSearch? found = await db.SavedSearches.AsNoTracking().SingleOrDefaultAsync(search => search.Id == savedSearchId, cancellationToken);
        return new FoundSavedSearch(found is null ? null : SavedSearchSummary.From(found, personId));
    }

    public async Task<long> SaveSearchAsync(NewSavedSearchForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        RefusalRules.Enforce(form.Content);
        long personId = RequireOwner();
        FilterRules.Enforce(form.Content.Where);
        RequireSearchable(form.Content);
        long id = 0;
        await db.ChangeHoldingPersonAsync(personId, async () =>
        {
            int place = await db.SavedSearches.Where(search => search.OwnerId == personId).NextPlaceAsync(cancellationToken);
            SavedSearch added = new() { OwnerId = personId, Name = form.Name.Trim(), Position = place };
            Fill(added, form.Content);
            db.SavedSearches.Add(added);
            await db.SaveChangesAsync(cancellationToken);
            id = added.Id;
        });
        return id;
    }

    public Task ChangeSavedSearchAsync(ChangeSavedSearchForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form.Content);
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
        return ChangeOwnAsync(form.SavedSearchId, async search =>
        {
            search.Name = form.Name.Trim();
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    public Task MoveSavedSearchAsync(MoveSavedSearchForm form, CancellationToken cancellationToken) =>
        ChangeOwnAsync(form.SavedSearchId, async search =>
        {
            List<SavedSearch> own = await db.SavedSearches.Where(other => other.OwnerId == search.OwnerId).OrderBy(other => other.Position).ThenBy(other => other.Id).ToListAsync(cancellationToken);
            own.Move(search, form.Places);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);

    public Task DeleteSavedSearchAsync(long savedSearchId, CancellationToken cancellationToken) =>
        ChangeOwnAsync(savedSearchId, async search =>
        {
            db.SavedSearches.Remove(search);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);

    private static void Fill(SavedSearch search, SavedSearchContent content)
    {
        search.Text = content.Text;
        search.FilterText = FilterAddress.Write(content.Where);
        search.ScopeText = content.Scope?.Write();
        search.ReportText = content.Report?.Write();
    }

    private static void RequireSearchable(SavedSearchContent content)
    {
        ReportCondition.Enforce(content.Report);
        if (!content.ToQuery().IsSearchable)
            throw new RefusedException(Refusal.EmptySavedSearch);
    }

    private long RequireOwner() =>
        session.IsAgent ? throw new RefusedException(Refusal.SavedSearchNotForAgents) : session.RequirePersonId();

    private Task ChangeOwnAsync(long savedSearchId, Func<SavedSearch, Task> change, CancellationToken cancellationToken)
    {
        long personId = RequireOwner();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            SavedSearch search = await db.SavedSearches.SingleOrDefaultAsync(other => other.Id == savedSearchId && other.OwnerId == personId, cancellationToken)
                                 ?? throw new RefusedException(Refusal.UnknownSavedSearch);
            await change(search);
        });
    }
}
