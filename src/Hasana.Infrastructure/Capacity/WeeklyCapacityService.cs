using Hasana.Application.Capacity;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Capacity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Capacity;

internal sealed class WeeklyCapacityService(HasanaDbContext db, ICurrentPerson currentPerson, ICurrentSession session) : IWeeklyCapacityService
{
    public async Task<IReadOnlyList<CapacityLine>> GetDefaultsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<CapacityMeasure> measures = await ReadMeasuresAsync(cancellationToken);
        List<WeeklyCapacityDefault> defaults = await db.WeeklyCapacityDefaults.AsNoTracking().ToListAsync(cancellationToken);
        return measures.Select(measure => new CapacityLine(measure, DefaultOf(measure, defaults), null)).ToList();
    }

    public async Task<IReadOnlyList<MemberCapacities>> GetForPeopleAsync(IReadOnlyList<long> personIds, CancellationToken cancellationToken)
    {
        IReadOnlyList<CapacityMeasure> measures = await ReadMeasuresAsync(cancellationToken);
        List<WeeklyCapacityDefault> defaults = await db.WeeklyCapacityDefaults.AsNoTracking().ToListAsync(cancellationToken);
        List<long> existing = await db.People.Where(person => personIds.Contains(person.Id)).Select(person => person.Id).ToListAsync(cancellationToken);
        List<WeeklyCapacityOverride> overrides = await db.WeeklyCapacityOverrides.AsNoTracking()
            .Where(capacity => existing.Contains(capacity.PersonId))
            .ToListAsync(cancellationToken);
        return existing.Select(personId => new MemberCapacities(personId, measures
            .Select(measure => new CapacityLine(measure, DefaultOf(measure, defaults), OverrideOf(measure, overrides.Where(capacity => capacity.PersonId == personId))))
            .ToList())).ToList();
    }

    public async Task SetDefaultAsync(DefaultCapacityForm form, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        CapacityMeasure measure = await ResolveAsync(form.Measure, cancellationToken);
        if (measure.Kind == CapacityMeasureKind.TaskCount && form.Value is null)
            throw new RefusedException(Refusal.InvalidWeeklyCapacity);

        RefuseFractionOfTasks(measure, form.Value);
        if (form.Value is { } value)
            await UpsertDefaultAsync(measure, value, cancellationToken);
        else
            await RemoveDefaultAsync(measure, cancellationToken);
    }

    public async Task SetOverrideAsync(MemberCapacityForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (!await db.People.AnyAsync(person => person.Id == form.PersonId, cancellationToken))
            throw new RefusedException(Refusal.UnknownPerson);
        if (!await MayOverrideAsync(form.PersonId, cancellationToken))
            throw new RefusedException(Refusal.CapacityChangeNotAllowed);

        CapacityMeasure measure = await ResolveAsync(form.Measure, cancellationToken);
        RefuseFractionOfTasks(measure, form.Value);
        if (form.Value is { } value)
            await UpsertOverrideAsync(form.PersonId, new CapacityValue(measure, value), cancellationToken);
        else
            await RemoveOverrideAsync(form.PersonId, measure, cancellationToken);
    }

    private Task UpsertDefaultAsync(CapacityMeasure measure, decimal value, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO weekly_capacity_defaults (kind, field_name, value) VALUES ({(int)measure.Kind}, {measure.FieldName}, {value})
             ON CONFLICT (kind, field_name) DO UPDATE SET value = EXCLUDED.value
             """, cancellationToken);

    private Task RemoveDefaultAsync(CapacityMeasure measure, CancellationToken cancellationToken) =>
        db.WeeklyCapacityDefaults.Where(capacity => capacity.Kind == measure.Kind && capacity.FieldName == measure.FieldName).ExecuteDeleteAsync(cancellationToken);

    private Task UpsertOverrideAsync(long personId, CapacityValue capacity, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO weekly_capacity_overrides (person_id, kind, field_name, value)
             VALUES ({personId}, {(int)capacity.Measure.Kind}, {capacity.Measure.FieldName}, {capacity.Value})
             ON CONFLICT (person_id, kind, field_name) DO UPDATE SET value = EXCLUDED.value
             """, cancellationToken);

    private Task RemoveOverrideAsync(long personId, CapacityMeasure measure, CancellationToken cancellationToken) =>
        db.WeeklyCapacityOverrides
            .Where(capacity => capacity.PersonId == personId && capacity.Kind == measure.Kind && capacity.FieldName == measure.FieldName)
            .ExecuteDeleteAsync(cancellationToken);

    private static decimal? DefaultOf(CapacityMeasure measure, IEnumerable<WeeklyCapacityDefault> defaults)
    {
        WeeklyCapacityDefault? stored = defaults.FirstOrDefault(capacity => capacity.Kind == measure.Kind && string.Equals(capacity.FieldName, measure.FieldName, StringComparison.OrdinalIgnoreCase));
        if (stored is not null)
            return stored.Value;

        return measure.Kind == CapacityMeasureKind.TaskCount ? WeeklyCapacityDefault.DEFAULT_TASK_COUNT : null;
    }

    private static decimal? OverrideOf(CapacityMeasure measure, IEnumerable<WeeklyCapacityOverride> overrides) =>
        overrides.FirstOrDefault(capacity => capacity.Kind == measure.Kind && string.Equals(capacity.FieldName, measure.FieldName, StringComparison.OrdinalIgnoreCase))?.Value;

    private static void RefuseFractionOfTasks(CapacityMeasure measure, decimal? value)
    {
        if (measure.Kind == CapacityMeasureKind.TaskCount && value is { } count && count != decimal.Truncate(count))
            throw new RefusedException(Refusal.InvalidWeeklyCapacity);
    }

    /// <summary>Task count, then each Number custom field name of the workspace by name, one for names that differ only in case.</summary>
    private async Task<IReadOnlyList<CapacityMeasure>> ReadMeasuresAsync(CancellationToken cancellationToken)
    {
        List<string> names = await db.CustomFields.AsNoTracking()
            .Where(field => field.Kind == CustomFieldKind.Number)
            .Select(field => field.Name)
            .Distinct()
            .ToListAsync(cancellationToken);
        IEnumerable<CapacityMeasure> fields = names
            .GroupBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Min(StringComparer.Ordinal)!)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .Select(CapacityMeasure.OfField);
        return [CapacityMeasure.TASK_COUNT, .. fields];
    }

    /// <summary>The workspace's own measure that <paramref name="asked" /> names, or refuses when none does.</summary>
    private async Task<CapacityMeasure> ResolveAsync(CapacityMeasure asked, CancellationToken cancellationToken)
    {
        if (asked.Kind == CapacityMeasureKind.TaskCount)
            return CapacityMeasure.TASK_COUNT;

        IReadOnlyList<CapacityMeasure> measures = await ReadMeasuresAsync(cancellationToken);
        foreach (CapacityMeasure measure in measures)
        {
            if (measure.IsSameAs(asked))
                return measure;
        }

        throw new RefusedException(Refusal.UnknownCapacityMeasure);
    }

    private async Task<bool> MayOverrideAsync(long personId, CancellationToken cancellationToken)
    {
        WorkspaceStanding standing = await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken);
        if (standing.IsWorkspaceAdmin)
            return true;

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        List<long> teamIds = await db.TeamMemberships.Where(membership => membership.PersonId == personId).Select(membership => membership.TeamId).ToListAsync(cancellationToken);
        return teamIds.Any(teamId => tree.RightsIn(teamId, standing).Has(TeamRight.Lead));
    }

    private readonly record struct CapacityValue(CapacityMeasure Measure, decimal Value);
}
