using Hasana.Application.Capacity;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Capacity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Capacity;

internal sealed class WeeklyCapacityService(HasanaDbContext db, ICurrentPerson currentPerson, ICurrentSession session, ILiveReach reach) : IWeeklyCapacityService
{
    public async Task<IReadOnlyList<WeeklyCapacityLine>> GetDefaultsAsync(CancellationToken cancellationToken) => await ReadDefaultLinesAsync(cancellationToken);

    public Task<IReadOnlyList<MemberWeeklyCapacities>> GetForWorkspaceAsync(CancellationToken cancellationToken) =>
        ReadForAsync(db.People.Where(person => person.DeactivatedAt == null).Select(person => person.Id), cancellationToken);

    public Task<IReadOnlyList<MemberWeeklyCapacities>> GetForTeamAsync(long teamId, CancellationToken cancellationToken) =>
        ReadForAsync(db.TeamMemberships.Where(membership => membership.TeamId == teamId && membership.Person.DeactivatedAt == null).Select(membership => membership.PersonId), cancellationToken);

    public async Task SetDefaultAsync(DefaultWeeklyCapacityForm form, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        WeeklyCapacityMeasure measure = await ResolveAsync(form.Measure, cancellationToken);
        if (!measure.AcceptsAsDefault(form.Value))
            throw new RefusedException(Refusal.InvalidWeeklyCapacity);

        if (form.Value is { } value)
            await UpsertAsync(db.WeeklyCapacityDefaults, new WeeklyCapacityDefault { Kind = measure.Kind, FieldName = measure.FieldName, Value = value }, cancellationToken);
        else
            await RemoveAsync(db.WeeklyCapacityDefaults, measure, cancellationToken);

        await reach.RecordCapacityAsync(db, personId: null, cancellationToken);
    }

    public async Task SetOverrideAsync(MemberWeeklyCapacityForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        bool? isDeactivated = await db.People.Where(person => person.Id == form.PersonId).Select(person => (bool?)(person.DeactivatedAt != null)).SingleOrDefaultAsync(cancellationToken);
        if (isDeactivated is null)
            throw new RefusedException(Refusal.UnknownPerson);
        if (isDeactivated == true)
            throw new RefusedException(Refusal.PersonDeactivated);
        if (!await MayOverrideAsync(form.PersonId, cancellationToken))
            throw new RefusedException(Refusal.WeeklyCapacityChangeNotAllowed);

        WeeklyCapacityMeasure measure = await ResolveAsync(form.Measure, cancellationToken);
        if (form.Value is { } value && !measure.Accepts(value))
            throw new RefusedException(Refusal.InvalidWeeklyCapacity);

        IQueryable<WeeklyCapacityOverride> own = db.WeeklyCapacityOverrides.Where(capacity => capacity.PersonId == form.PersonId);
        if (form.Value is { } capacityValue)
            await UpsertAsync(own, new WeeklyCapacityOverride { PersonId = form.PersonId, Kind = measure.Kind, FieldName = measure.FieldName, Value = capacityValue }, cancellationToken);
        else
            await RemoveAsync(own, measure, cancellationToken);

        await reach.RecordCapacityAsync(db, form.PersonId, cancellationToken);
    }

    private Task UpsertAsync<T>(IQueryable<T> scope, T capacity, CancellationToken cancellationToken) where T : WeeklyCapacityBase =>
        db.ChangeResolvingConflictsAsync(async () =>
        {
            WeeklyCapacityMeasureKind kind = capacity.Kind;
            string fieldName = capacity.FieldName;
            decimal value = capacity.Value;
            int updated = await scope.Where(stored => stored.Kind == kind && stored.FieldName == fieldName)
                .ExecuteUpdateAsync(set => set.SetProperty(stored => stored.Value, value), cancellationToken);
            if (updated > 0)
                return;

            db.Set<T>().Add(capacity);
            await db.SaveChangesAsync(cancellationToken);
        });

    private static Task RemoveAsync<T>(IQueryable<T> scope, WeeklyCapacityMeasure measure, CancellationToken cancellationToken) where T : WeeklyCapacityBase
    {
        WeeklyCapacityMeasureKind kind = measure.Kind;
        string fieldName = measure.FieldName;
        return scope.Where(stored => stored.Kind == kind && stored.FieldName == fieldName).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>The Weekly capacity of each person <paramref name="personIds" /> selects, by person id.</summary>
    private async Task<IReadOnlyList<MemberWeeklyCapacities>> ReadForAsync(IQueryable<long> personIds, CancellationToken cancellationToken)
    {
        List<WeeklyCapacityLine> defaults = await ReadDefaultLinesAsync(cancellationToken);
        List<long> ids = await personIds.OrderBy(id => id).ToListAsync(cancellationToken);
        ILookup<long, WeeklyCapacityOverride> overrides = (await db.WeeklyCapacityOverrides.AsNoTracking()
            .Where(capacity => personIds.Contains(capacity.PersonId))
            .ToListAsync(cancellationToken)).ToLookup(capacity => capacity.PersonId);
        return ids.Select(personId => new MemberWeeklyCapacities(personId, defaults
            .Select(line => line with { Override = overrides[personId].FirstOrDefault(capacity => capacity.Measure.IsSameAs(line.Measure))?.Value })
            .ToList())).ToList();
    }

    private async Task<List<WeeklyCapacityLine>> ReadDefaultLinesAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<WeeklyCapacityMeasure> measures = await ReadMeasuresAsync(cancellationToken);
        List<WeeklyCapacityDefault> defaults = await db.WeeklyCapacityDefaults.AsNoTracking().ToListAsync(cancellationToken);
        return measures
            .Select(measure => new WeeklyCapacityLine(measure, defaults.FirstOrDefault(stored => stored.Measure.IsSameAs(measure))?.Value ?? measure.BuiltInDefault, null))
            .ToList();
    }

    /// <summary>Task count, then each Number custom field name of the workspace by name, one for names that differ only in case.</summary>
    private async Task<IReadOnlyList<WeeklyCapacityMeasure>> ReadMeasuresAsync(CancellationToken cancellationToken)
    {
        List<string> names = await db.CustomFields.AsNoTracking()
            .Where(field => field.Kind == CustomFieldKind.Number)
            .Select(field => field.Name)
            .Distinct()
            .ToListAsync(cancellationToken);
        IEnumerable<WeeklyCapacityMeasure> fields = names
            .GroupBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Min(StringComparer.Ordinal)!)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .Select(WeeklyCapacityMeasure.OfField);
        return [WeeklyCapacityMeasure.TASK_COUNT, .. fields];
    }

    /// <summary>The workspace's own measure that <paramref name="asked" /> names, or refuses when none does.</summary>
    private async Task<WeeklyCapacityMeasure> ResolveAsync(WeeklyCapacityMeasure asked, CancellationToken cancellationToken)
    {
        IReadOnlyList<WeeklyCapacityMeasure> measures = await ReadMeasuresAsync(cancellationToken);
        foreach (WeeklyCapacityMeasure measure in measures)
        {
            if (measure.IsSameAs(asked))
                return measure;
        }

        throw new RefusedException(Refusal.UnknownWeeklyCapacityMeasure);
    }

    private async Task<bool> MayOverrideAsync(long personId, CancellationToken cancellationToken)
    {
        WorkspaceStanding standing = await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken);
        if (standing.IsWorkspaceAdmin)
            return true;

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        List<long> teamIds = await db.TeamMemberships.Where(membership => membership.PersonId == personId).Select(membership => membership.TeamId).ToListAsync(cancellationToken);
        return teamIds.Any(teamId => WeeklyCapacityOverride.MayBeSetBy(tree.RightsIn(teamId, standing)));
    }
}
