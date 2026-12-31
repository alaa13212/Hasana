using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleGoneNames(HasanaDbContext db) : IRuleGoneNames
{
    /// <summary>What Rules name, those of deleted projects too.</summary>
    private IQueryable<RuleNaming> Namings => db.RuleNamings.IgnoreQueryFilters();

    public async Task KeepSectionsAsync(IReadOnlyCollection<Section> sections, CancellationToken cancellationToken)
    {
        if (sections.Count == 0)
            return;

        long[] namedIds = await NamedAmongAsync(new NamedThings(RuleThing.Section, sections.Select(section => section.Id).ToArray()), cancellationToken);
        db.RuleGoneNames.AddRange(sections.Where(section => namedIds.Contains(section.Id))
            .Select(section => new RuleGoneName { Thing = RuleThing.Section, ThingId = section.Id, ProjectId = section.ProjectId, Name = section.Name }));
    }

    public async Task KeepMySectionsAsync(IReadOnlyCollection<MyTaskSection> sections, CancellationToken cancellationToken)
    {
        if (sections.Count == 0)
            return;

        long[] namedIds = await NamedAmongAsync(new NamedThings(RuleThing.MyTaskSection, sections.Select(section => section.Id).ToArray()), cancellationToken);
        db.RuleGoneNames.AddRange(sections.Where(section => namedIds.Contains(section.Id))
            .Select(section => new RuleGoneName { Thing = RuleThing.MyTaskSection, ThingId = section.Id, ProjectId = RuleGoneName.NO_PROJECT, Name = section.Name }));
    }

    public async Task KeepKindsAsync(long teamId, CancellationToken cancellationToken) =>
        db.RuleGoneNames.AddRange(await db.DeliverableKinds.Where(kind => kind.TeamId == teamId && kind.Name != "" && Namings.Any(naming => naming.Thing == RuleThing.DeliverableKind && naming.ThingId == kind.Id))
            .Select(kind => new RuleGoneName { Thing = RuleThing.DeliverableKind, ThingId = kind.Id, ProjectId = RuleGoneName.NO_PROJECT, Name = kind.Name }).ToListAsync(cancellationToken));

    public async Task KeepTasksAsync(long[] taskIds, CancellationToken cancellationToken)
    {
        long[] namedIds = await NamedAmongAsync(new NamedThings(RuleThing.Task, taskIds), cancellationToken);
        if (namedIds.Length == 0)
            return;

        db.RuleGoneNames.AddRange(await db.Tasks.IgnoreQueryFilters().Where(task => namedIds.Contains(task.Id))
            .Select(task => new RuleGoneName { Thing = RuleThing.Task, ThingId = task.Id, ProjectId = task.ProjectId, Name = task.Name }).ToListAsync(cancellationToken));
    }

    public async Task KeepFormsAsync(IQueryable<Form> forms, CancellationToken cancellationToken) =>
        db.RuleGoneNames.AddRange(await forms.Where(form => Namings.Any(naming => naming.Thing == RuleThing.Form && naming.ThingId == form.Id))
            .Select(form => new RuleGoneName { Thing = RuleThing.Form, ThingId = form.Id, ProjectId = form.ProjectId, Name = form.Name }).ToListAsync(cancellationToken));

    public Task TraceFieldsAsync(long[] fieldIds, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
             SELECT 1 FROM custom_fields WHERE id = ANY({fieldIds}) ORDER BY id FOR NO KEY UPDATE;
             SELECT 1 FROM rule_field_namings WHERE (kind, name) IN (SELECT kind, lower(name) FROM custom_fields WHERE id = ANY({fieldIds})) ORDER BY rule_id, name, kind FOR NO KEY UPDATE;
             UPDATE rule_field_namings AS naming SET field_ids = naming.field_ids || ARRAY(SELECT unnest(called.ids) EXCEPT SELECT unnest(naming.field_ids))
             FROM (SELECT kind, lower(name) AS name, array_agg(id) AS ids FROM custom_fields WHERE id = ANY({fieldIds}) GROUP BY kind, lower(name)) AS called
             WHERE naming.kind = called.kind AND naming.name = called.name AND NOT called.ids <@ naming.field_ids
             """,
            cancellationToken);

    public async Task KeepProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        await db.RuleGoneNames.Where(name => name.ProjectId == projectId
                                                   && (name.Thing == RuleThing.Role || !Namings.Any(naming => naming.Thing == name.Thing && naming.ThingId == name.ThingId))).ExecuteDeleteAsync(cancellationToken);
        await KeepFormsAsync(db.Forms.IgnoreQueryFilters().Where(form => form.ProjectId == projectId), cancellationToken);
        IQueryable<CustomField> fields = db.CustomFields.Where(field => field.ProjectId == projectId);
        await TraceFieldsAsync(await fields.Select(field => field.Id).ToArrayAsync(cancellationToken), cancellationToken);
        db.RuleGoneNames.AddRange(await fields.Where(field => db.RuleFieldNamings.Any(naming => naming.FieldIds.Contains(field.Id)) || Namings.Any(naming => naming.Thing == RuleThing.Field && naming.ThingId == field.Id))
            .Select(field => new RuleGoneName { Thing = RuleThing.Field, ThingId = field.Id, ProjectId = projectId, Name = field.Name }).ToListAsync(cancellationToken));
        bool isNamed = await Namings.AnyAsync(naming => naming.Thing == RuleThing.Project && naming.ThingId == projectId, cancellationToken);
        if (!isNamed && db.RuleGoneNames.Local.All(name => name.ProjectId != projectId) && !await db.RuleGoneNames.AnyAsync(name => name.ProjectId == projectId, cancellationToken))
            return;

        Project project = await db.Projects.IgnoreQueryFilters().AsNoTracking().Include(item => item.Members).SingleAsync(item => item.Id == projectId, cancellationToken);
        db.RuleGoneProjects.Add(new RuleGoneProject { ProjectId = projectId, TeamId = project.TeamId, Visibility = project.Visibility, MemberIds = project.Members.Select(member => member.PersonId).ToArray() });
        if (isNamed)
            db.RuleGoneNames.Add(new RuleGoneName { Thing = RuleThing.Project, ThingId = projectId, ProjectId = projectId, Name = project.Name });
    }

    /// <summary>The ids of those of <paramref name="things" /> that a Rule names.</summary>
    private Task<long[]> NamedAmongAsync(NamedThings things, CancellationToken cancellationToken)
    {
        (RuleThing thing, long[] ids) = (things.Thing, things.Ids.ToArray());
        return Namings.Where(naming => naming.Thing == thing && ids.Contains(naming.ThingId)).Select(naming => naming.ThingId).Distinct().ToArrayAsync(cancellationToken);
    }
}
