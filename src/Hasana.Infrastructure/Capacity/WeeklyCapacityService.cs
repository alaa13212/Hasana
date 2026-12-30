using Hasana.Application.Capacity;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Capacity;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Capacity;

internal sealed class WeeklyCapacityService(HasanaDbContext db, ICurrentPerson currentPerson, ICurrentSession session, ILiveReach reach, IChangeList changes) : IWeeklyCapacityService
{
    public async Task<IReadOnlyList<WeeklyCapacityLine>> GetDefaultsAsync(CancellationToken cancellationToken) => await db.ReadWeeklyCapacityDefaultsAsync(await db.ReadWeeklyCapacityMeasuresAsync(cancellationToken), cancellationToken);

    public Task<IReadOnlyList<MemberWeeklyCapacities>> GetForWorkspaceAsync(CancellationToken cancellationToken) =>
        ReadForAsync(db.People.Where(person => person.DeactivatedAt == null).Select(person => person.Id), cancellationToken);

    public Task<IReadOnlyList<MemberWeeklyCapacities>> GetForTeamAsync(long teamId, CancellationToken cancellationToken) =>
        ReadForAsync(db.TeamMemberships.Where(membership => membership.TeamId == teamId && membership.Person.DeactivatedAt == null).Select(membership => membership.PersonId), cancellationToken);

    public async Task SetDefaultAsync(DefaultWeeklyCapacityForm form, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        WeeklyCapacityMeasure measure = await db.ResolveWeeklyCapacityMeasureAsync(form.Measure, cancellationToken);
        if (!measure.AcceptsAsDefault(form.Value))
            throw new RefusedException(Refusal.InvalidWeeklyCapacity);

        await db.ChangeHoldingOrganisationAsync(async () =>
        {
            WeeklyCapacityDefault? stored = (await db.WeeklyCapacityDefaults.ToListAsync(cancellationToken)).Find(capacity => capacity.Measure.IsSameAs(measure));
            decimal? before = stored?.Value ?? measure.BuiltInDefault;
            if (before == form.Value)
                return;

            if (form.Value is not { } value)
                db.WeeklyCapacityDefaults.Remove(stored!);
            else if (stored is not null)
                stored.Value = value;
            else
                db.WeeklyCapacityDefaults.Add(new WeeklyCapacityDefault { Kind = measure.Kind, FieldName = measure.FieldName, Value = value });

            changes.Add(admin, OrganisationSettingChange.OfWeeklyCapacity(new RecordedCapacityChange(measure, before, form.Value)));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });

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

        WeeklyCapacityMeasure measure = await db.ResolveWeeklyCapacityMeasureAsync(form.Measure, cancellationToken);
        if (form.Value is { } value && !measure.Accepts(value))
            throw new RefusedException(Refusal.InvalidWeeklyCapacity);

        IQueryable<WeeklyCapacityOverride> own = db.WeeklyCapacityOverrides.Where(capacity => capacity.PersonId == form.PersonId);
        if (form.Value is { } capacityValue)
            await UpsertAsync(own, new WeeklyCapacityOverride { PersonId = form.PersonId, Kind = measure.Kind, FieldName = measure.FieldName, Value = capacityValue }, cancellationToken);
        else
            await RemoveAsync(own, measure, cancellationToken);

        await reach.RecordCapacityAsync(db, form.PersonId, cancellationToken);
    }

    private Task UpsertAsync(IQueryable<WeeklyCapacityOverride> scope, WeeklyCapacityOverride capacity, CancellationToken cancellationToken) =>
        db.ChangeResolvingConflictsAsync(async () =>
        {
            WeeklyCapacityMeasureKind kind = capacity.Kind;
            string fieldName = capacity.FieldName;
            decimal value = capacity.Value;
            int updated = await scope.Where(stored => stored.Kind == kind && stored.FieldName == fieldName)
                .ExecuteUpdateAsync(set => set.SetProperty(stored => stored.Value, value), cancellationToken);
            if (updated > 0)
                return;

            db.WeeklyCapacityOverrides.Add(capacity);
            await db.SaveChangesAsync(cancellationToken);
        });

    private static Task RemoveAsync(IQueryable<WeeklyCapacityOverride> scope, WeeklyCapacityMeasure measure, CancellationToken cancellationToken)
    {
        WeeklyCapacityMeasureKind kind = measure.Kind;
        string fieldName = measure.FieldName;
        return scope.Where(stored => stored.Kind == kind && stored.FieldName == fieldName).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>The Weekly capacity of every measure of each person <paramref name="personIds" /> selects, by person id.</summary>
    private async Task<IReadOnlyList<MemberWeeklyCapacities>> ReadForAsync(IQueryable<long> personIds, CancellationToken cancellationToken) =>
        await db.ReadWeeklyCapacitiesAsync(await db.ReadWeeklyCapacityMeasuresAsync(cancellationToken), personIds, cancellationToken);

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
