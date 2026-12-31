using Hasana.Application.Rules;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleFaults(HasanaDbContext db, IVisibility visibility) : IRuleFaults
{
    public Task<IReadOnlyDictionary<Rule, IReadOnlyList<RuleFault>>> ReadAsync(IReadOnlyCollection<Rule> rules, ReadScope? reader, CancellationToken cancellationToken) =>
        ReadAsync(rules, new Reading(reader), cancellationToken);

    public async Task<IReadOnlyDictionary<Rule, IReadOnlyList<RuleFault>>> ReadInTemplateAsync(ProjectTemplate template, IReadOnlyCollection<Rule> rules, CancellationToken cancellationToken) =>
        await ReadAsync(rules, new Reading(await visibility.GetScopeAsync(cancellationToken)) { Template = template }, cancellationToken);

    public async Task<RuleFindings> FindAsync(Rule rule, CancellationToken cancellationToken) => (await FindAsync([rule], cancellationToken))[rule];

    public async Task<IReadOnlyDictionary<Rule, RuleFindings>> FindAsync(IReadOnlyCollection<Rule> rules, CancellationToken cancellationToken) =>
        (await ReadAsync(rules, new Reading(null) { ShouldCountRestorable = true }, cancellationToken)).ToDictionary(found => found.Key, found => FindingsOf(found.Value));

    private async Task<IReadOnlyDictionary<Rule, IReadOnlyList<RuleFault>>> ReadAsync(IReadOnlyCollection<Rule> rules, Reading reading, CancellationToken cancellationToken)
    {
        (ReadScope? reader, ProjectTemplate? template) = (reading.Reader, reading.Template);
        Dictionary<Rule, IReadOnlyList<RuleUse>> uses = rules.ToDictionary(rule => rule, rule => RuleUses.Of(rule, cancellationToken));
        List<RuleUse> all = uses.Values.SelectMany(used => used).ToList();
        FoundThings found = await ReadThingsAsync(all, reading.ShouldCountRestorable, cancellationToken);
        if (template is not null)
            found = found.In(template);

        List<RuleUse> gone = all.Where(use => found.ReasonAgainst(use) is not null).ToList();
        GoneNames names = reader is null || gone.Count == 0 ? GoneNames.NONE : await NameAsync(gone, reader, cancellationToken) with { FieldNames = await ReadFieldNamesAsync() };
        return uses.ToDictionary(used => used.Key, IReadOnlyList<RuleFault> (used) => used.Value.Where(use => found.ReasonAgainst(use) is not null).Select(use => FaultOf(used.Key, use)).Distinct().ToList());

        RuleFault FaultOf(Rule rule, RuleUse use) => RuleFault.Of(use.Part, (found.ReasonAgainst(use)!.Value, names.NameOf(rule, use) ?? (use.Holder.IsIntake ? null : use.WrittenName)));

        async Task<ILookup<long, NamedField>> ReadFieldNamesAsync()
        {
            long[] askingIds = uses.Where(used => used.Value.Any(use => use.WrittenKind is not null)).Select(used => used.Key.Id).ToArray();
            return askingIds.Length == 0 ? GoneNames.NONE.FieldNames : await db.ReadKnownFieldNamesAsync(reader, askingIds, cancellationToken);
        }
    }

    private static RuleFindings FindingsOf(IReadOnlyList<RuleFault> faults) =>
        new(RuleFault.HealthOf(faults), faults.Where(fault => fault.Part.Id != 0).DistinctBy(fault => (fault.Part.Thing, fault.Part.Id)).ToDictionary(fault => (fault.Part.Thing, fault.Part.Id), fault => fault.Reason));

    private static long[] IdsOf(IEnumerable<RuleUse> uses, RuleThing thing) => uses.Where(use => use.Part.Thing == thing && use.Part.Id != 0).Select(use => use.Part.Id).Distinct().ToArray();

    /// <summary>Reads what there is of everything <paramref name="uses" /> name, with the removed sections that can still be put back if <paramref name="shouldCountRestorable" />.</summary>
    private async Task<FoundThings> ReadThingsAsync(List<RuleUse> uses, bool shouldCountRestorable, CancellationToken cancellationToken)
    {
        RuleHolder[] holders = uses.Select(use => use.Holder).Distinct().ToArray();
        long[] ownIds = holders.Select(holder => holder.ProjectId).OfType<long>().ToArray();
        bool isOfAnyProject = holders.Any(holder => !holder.IsProject);
        string[] fieldNames = uses.Select(use => use.WrittenField?.Name).OfType<string>().Distinct().ToArray();
        long[] assignedIds = uses.Where(use => use.IsAssigned).Select(use => use.Part.Id).Distinct().ToArray();
        (long[] projectIds, long[] sectionIds, long[] personIds, long[] teamIds) = (IdsOf(uses, RuleThing.Project), IdsOf(uses, RuleThing.Section), IdsOf(uses, RuleThing.Person), IdsOf(uses, RuleThing.Team));
        (long[] fieldIds, long[] optionIds, long[] tagIds, long[] taskIds) = (IdsOf(uses, RuleThing.Field), IdsOf(uses, RuleThing.Option), IdsOf(uses, RuleThing.Tag), IdsOf(uses, RuleThing.Task));
        (long[] roleIds, long[] formIds, long[] mySectionIds, long[] kindIds) = (IdsOf(uses, RuleThing.Role), IdsOf(uses, RuleThing.Form), IdsOf(uses, RuleThing.MyTaskSection), IdsOf(uses, RuleThing.DeliverableKind));
        return new FoundThings
        {
            ProjectIds = (await ListAsync(projectIds, db.Projects.Where(project => projectIds.Contains(project.Id)).Select(project => project.Id))).ToHashSet(),
            Sections = (await ListAsync(sectionIds, db.Sections.Where(section => sectionIds.Contains(section.Id)).Select(section => new { section.ProjectId, section.Id })
                    .Concat(db.RemovedSections.Where(section => shouldCountRestorable && sectionIds.Contains(section.Id)).Select(section => new { section.ProjectId, section.Id }))))
                .Select(section => (section.ProjectId, section.Id)).ToHashSet(),
            People = (await ListAsync(personIds, db.People.AsNoTracking().Where(person => personIds.Contains(person.Id)))).ToDictionary(person => person.Id),
            TeamsOf = (await ListAsync(assignedIds, db.TeamMemberships.AsNoTracking().Include(seat => seat.Team).Where(seat => assignedIds.Contains(seat.PersonId) && seat.Role != TeamRole.Guest)))
                .ToLookup(seat => seat.PersonId, seat => seat.Team),
            Owners = (await ListAsync(assignedIds, db.Projects.AsNoTracking().Where(project => ownIds.Contains(project.Id)))).Select(project => (Holder: RuleHolder.OfProject(project.Id), project.TeamId))
                .Concat(holders.Where(holder => holder.IsIntake).Select(holder => (Holder: holder, TeamId: holder.TeamId!.Value))).ToDictionary(owned => owned.Holder, owned => owned.TeamId),
            Teams = (await ListAsync(teamIds, db.Teams.AsNoTracking().Where(team => teamIds.Contains(team.Id)))).ToDictionary(team => team.Id),
            Fields = (await ListAsync(fieldIds, db.CustomFields.AsNoTracking().Where(field => fieldIds.Contains(field.Id) && db.Projects.Any(project => project.Id == field.ProjectId)))).ToDictionary(field => field.Id),
            FieldNames = fieldNames.Length == 0
                ? []
                : (await db.OfferedFields().Where(field => fieldNames.Contains(field.Name.ToLower()))
                    .Select(field => new { field.Name, field.Kind }).Distinct().ToListAsync(cancellationToken)).Select(field => new NamedField(field.Name, field.Kind)).ToHashSet(),
            OptionIds = (await ListAsync(optionIds, db.CustomFieldOptions.Where(option => optionIds.Contains(option.Id)).Select(option => option.Id))).ToHashSet(),
            Tags = (await ListAsync(tagIds, db.ProjectTags.AsNoTracking().Where(listing => tagIds.Contains(listing.TagId) && (isOfAnyProject || ownIds.Contains(listing.ProjectId)) && db.Projects.Any(project => project.Id == listing.ProjectId))))
                .Select(listing => (listing.ProjectId, listing.TagId)).ToHashSet(),
            Tasks = (await ListAsync(taskIds, db.Tasks.Where(task => taskIds.Contains(task.Id)).Select(task => new { task.Id, task.ProjectId }))).ToDictionary(task => task.Id, task => task.ProjectId),
            FormIds = (await ListAsync(formIds, db.Forms.Where(form => formIds.Contains(form.Id)).Select(form => form.Id))).ToHashSet(),
            MyTaskSectionIds = (await ListAsync(mySectionIds,
                db.MyTaskSections.Where(section => mySectionIds.Contains(section.Id) && (shouldCountRestorable || section.RemovedAt == null)).Select(section => section.Id))).ToHashSet(),
            KindIds = (await ListAsync(kindIds, db.DeliverableKinds.Where(kind => kindIds.Contains(kind.Id)).Select(kind => kind.Id))).ToHashSet(),
            RoleFillings = (await ListAsync(roleIds, db.RuleGoneNames.AsNoTracking().Where(name => name.Thing == RuleThing.Role && roleIds.Contains(name.ThingId) && ownIds.Contains(name.ProjectId))))
                .ToDictionary(name => (name.ProjectId, name.ThingId), name => name.RoleFilling),
        };

        Task<List<T>> ListAsync<T>(long[] ids, IQueryable<T> things) => ids.Length == 0 ? Task.FromResult(new List<T>()) : things.ToListAsync(cancellationToken);
    }

    /// <summary>What the things <paramref name="gone" /> name are or were called, as far as <paramref name="reader" /> may know, with the Template roles of each Rule's own project.</summary>
    private async Task<GoneNames> NameAsync(List<RuleUse> gone, ReadScope reader, CancellationToken cancellationToken)
    {
        Dictionary<(RuleThing, long), string> names = [];
        IQueryable<Project> projects = db.Projects.IgnoreQueryFilters().Where(reader.Projects);
        bool isOfAnyProject = gone.Exists(use => !use.Holder.IsProject);
        IQueryable<RuleGoneProject> purged = db.RuleGoneProjects.Where(reader.GoneProjects);
        IQueryable<RuleGoneName> kept = db.RuleGoneNames.Where(name => projects.Any(project => project.Id == name.ProjectId) || purged.Any(project => project.ProjectId == name.ProjectId));
        await AddKeptAsync(RuleThing.Section);
        await AddAsync(RuleThing.Person, db.People.Select(person => new GoneThing { Id = person.Id, Name = person.Name }));
        await AddAsync(RuleThing.Team, db.Teams.Select(team => new GoneThing { Id = team.Id, Name = team.Name }).Concat(db.GoneTeams.Select(team => new GoneThing { Id = team.Id, Name = team.Name })));
        await AddAsync(RuleThing.Field, db.CustomFields.Where(field => !isOfAnyProject || projects.Any(project => project.Id == field.ProjectId)).Select(field => new GoneThing { Id = field.Id, Name = field.Name }));
        await AddAsync(RuleThing.Tag, db.Tags.Where(_ => !isOfAnyProject).Select(tag => new GoneThing { Id = tag.Id, Name = tag.Name }));
        await AddAsync(RuleThing.Project, projects.Select(project => new GoneThing { Id = project.Id, Name = project.Name }));
        await AddAsync(RuleThing.Task, db.Tasks.IgnoreQueryFilters().Where(reader.Tasks).Select(task => new GoneThing { Id = task.Id, Name = task.Name }));
        await AddAsync(RuleThing.Form, db.Forms.IgnoreQueryFilters().Where(form => projects.Any(project => project.Id == form.ProjectId)).Select(form => new GoneThing { Id = form.Id, Name = form.Name }));
        await AddAsync(RuleThing.MyTaskSection, db.MyTaskSections.Select(section => new GoneThing { Id = section.Id, Name = section.Name })
            .Concat(NamesOf(RuleThing.MyTaskSection)));
        await AddAsync(RuleThing.DeliverableKind, NamesOf(RuleThing.DeliverableKind));
        await AddKeptAsync(RuleThing.Field);
        await AddKeptAsync(RuleThing.Form);
        await AddKeptAsync(RuleThing.Project);
        await AddKeptAsync(RuleThing.Task);
        long[] roleIds = IdsOf(gone, RuleThing.Role);
        long[] ownIds = gone.Where(use => use.Part.Thing == RuleThing.Role).Select(use => use.Holder.ProjectId).OfType<long>().Distinct().ToArray();
        Dictionary<(long, long), string> roles = roleIds.Length == 0
            ? []
            : await kept.Where(name => name.Thing == RuleThing.Role && roleIds.Contains(name.ThingId) && ownIds.Contains(name.ProjectId))
                .ToDictionaryAsync(name => (name.ProjectId, name.ThingId), name => name.Name, cancellationToken);
        return GoneNames.NONE with { Things = names, Roles = roles };

        IQueryable<GoneThing> NamesOf(RuleThing thing) => db.RuleGoneNames.Where(name => name.Thing == thing).Select(name => new GoneThing { Id = name.ThingId, Name = name.Name });

        Task AddKeptAsync(RuleThing thing) => AddAsync(thing, kept.Where(name => name.Thing == thing).Select(name => new GoneThing { Id = name.ThingId, Name = name.Name }));

        async Task AddAsync(RuleThing thing, IQueryable<GoneThing> things)
        {
            IEnumerable<RuleUse> kin = gone.Where(use => use is not { Part.Thing: RuleThing.Section, WithinId: ProjectTemplate.NEW_PROJECT_ID });
            long[] ids = IdsOf(kin, thing).Where(id => !names.ContainsKey((thing, id))).ToArray();
            if (ids.Length == 0)
                return;

            foreach (GoneThing named in await things.Where(item => ids.Contains(item.Id)).ToListAsync(cancellationToken))
                names[(thing, named.Id)] = named.Name;
        }
    }

    private sealed class GoneThing
    {
        public long Id { get; init; }

        public string Name { get; init; } = string.Empty;
    }

    /// <summary>Who the names are read for, if anyone.</summary>
    private readonly record struct Reading(ReadScope? Reader)
    {
        /// <summary>The project template the Rules are in; null for none.</summary>
        public ProjectTemplate? Template { get; init; }

        /// <summary>Whether a removed section that can still be put back counts as there.</summary>
        public bool ShouldCountRestorable { get; init; }
    }
}
