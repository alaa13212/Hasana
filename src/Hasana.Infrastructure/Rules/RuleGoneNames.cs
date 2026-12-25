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

    public async Task KeepTasksAsync(long[] taskIds, CancellationToken cancellationToken)
    {
        long[] namedIds = await NamedAmongAsync(new NamedThings(RuleThing.Task, taskIds), cancellationToken);
        if (namedIds.Length == 0)
            return;

        db.RuleGoneNames.AddRange(await db.Tasks.IgnoreQueryFilters().Where(task => namedIds.Contains(task.Id))
            .Select(task => new RuleGoneName { Thing = RuleThing.Task, ThingId = task.Id, ProjectId = task.ProjectId, Name = task.Name }).ToListAsync(cancellationToken));
    }

    public async Task TraceFieldsAsync(IQueryable<CustomField> fields, CancellationToken cancellationToken)
    {
        foreach (CustomField field in await fields.AsNoTracking().ToListAsync(cancellationToken))
        {
            (long id, CustomFieldKind kind, string name) = (field.Id, field.Kind, field.Name.ToLowerInvariant());
            await db.Database.ExecuteSqlAsync($"UPDATE rule_field_namings SET field_ids = array_append(field_ids, {id}) WHERE kind = {(int)kind} AND name = {name} AND {id} <> ALL (field_ids)", cancellationToken);
        }
    }

    public async Task KeepProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        await db.RuleGoneNames.Where(name => name.ProjectId == projectId
                                                   && (name.Thing == RuleThing.Role || !Namings.Any(naming => naming.Thing == name.Thing && naming.ThingId == name.ThingId))).ExecuteDeleteAsync(cancellationToken);
        db.RuleGoneNames.AddRange(await db.Forms.IgnoreQueryFilters().Where(form => form.ProjectId == projectId && Namings.Any(naming => naming.Thing == RuleThing.Form && naming.ThingId == form.Id))
            .Select(form => new RuleGoneName { Thing = RuleThing.Form, ThingId = form.Id, ProjectId = projectId, Name = form.Name }).ToListAsync(cancellationToken));
        IQueryable<CustomField> fields = db.CustomFields.Where(field => field.ProjectId == projectId);
        await TraceFieldsAsync(fields, cancellationToken);
        db.RuleGoneNames.AddRange(await fields.Where(field => db.RuleFieldNamings.Any(naming => naming.FieldIds.Contains(field.Id)))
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
