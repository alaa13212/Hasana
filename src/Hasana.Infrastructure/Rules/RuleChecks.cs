using Hasana.Application.Jobs;
using Hasana.Application.Rules;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleChecks(HasanaDbContext db, IJobQueue jobs, IRuleGoneNames goneNames) : IRuleChecks
{
    private List<NamedThings> _things = [];
    private List<long> _ruleIds = [];
    private List<long> _projectIds = [];
    private List<long> _personIds = [];
    private List<NamedField> _fields = [];

    public async Task NoteAsync(CancellationToken cancellationToken)
    {
        List<Section> sections = Entries<Section>(entry => entry.State == EntityState.Deleted).Select(entry => entry.Entity).ToList();
        await goneNames.KeepSectionsAsync(sections, cancellationToken);
        List<MyTaskSection> mySections = Entries<MyTaskSection>(entry => entry.State == EntityState.Deleted).Select(entry => entry.Entity).ToList();
        await goneNames.KeepMySectionsAsync(mySections, cancellationToken);
        if (Entries<CustomField>(entry => IsChanged(entry, nameof(CustomField.Name))).Select(entry => entry.Entity.Id).ToArray() is { Length: > 0 } renamedIds)
            await goneNames.TraceFieldsAsync(renamedIds, cancellationToken);

        Note(RuleThing.Section, sections.Select(section => section.Id));
        Note(RuleThing.MyTaskSection, mySections.Select(section => section.Id));
        Note(RuleThing.Field, Entries<CustomField>(entry => IsChanged(entry, nameof(CustomField.IsOffList))).Select(entry => entry.Entity.Id));
        _fields.AddRange(Entries<CustomField>(entry => entry.State == EntityState.Added || IsChanged(entry, nameof(CustomField.IsOffList)) || IsChanged(entry, nameof(CustomField.Name)))
            .SelectMany(entry => new[] { entry.Property(field => field.Name).OriginalValue, entry.Entity.Name }.Select(name => new NamedField(name, entry.Entity.Kind))));
        Note(RuleThing.Tag, Entries<ProjectTag>(entry => entry.State is EntityState.Added or EntityState.Deleted).Select(entry => entry.Entity.TagId));
        List<long> switchedIds = Entries<Person>(entry => IsChanged(entry, nameof(Person.DeactivatedAt))).Select(entry => entry.Entity.Id).ToList();
        Note(RuleThing.Person, Entries<TeamMembership>(entry => entry.State is EntityState.Added or EntityState.Deleted || IsChanged(entry, nameof(TeamMembership.Role))).Select(entry => entry.Entity.PersonId)
            .Concat(switchedIds));
        _personIds.AddRange(switchedIds);
        _ruleIds.AddRange(Entries<Rule>(entry => entry.Entity.IsOn && IsChanged(entry, nameof(Rule.IsOn))).Select(entry => entry.Entity.Id));
        _projectIds.AddRange(Entries<Project>(entry => IsChanged(entry, nameof(Project.CompletedAt))).Select(entry => entry.Entity.Id));
    }

    public async Task QueueNotedAsync(CancellationToken cancellationToken)
    {
        if (_things.Count == 0 && _ruleIds.Count == 0 && _projectIds.Count == 0 && _personIds.Count == 0 && _fields.Count == 0)
            return;

        (List<NamedThings> things, List<long> ruleIds, List<NamedField> fields) = (_things, _ruleIds, _fields);
        (List<long> projectIds, List<long> personIds) = (_projectIds, _personIds);
        Forget();
        foreach (NamedThings named in things)
            ruleIds.AddRange(await IdsNamingAsync(named, cancellationToken));

        foreach (IGrouping<CustomFieldKind, NamedField> ofKind in fields.GroupBy(field => field.Kind))
            ruleIds.AddRange(await db.Rules.AskingByName(ofKind.Key, ofKind.Select(field => field.Name)).Select(rule => rule.Id).ToListAsync(cancellationToken));

        if (projectIds.Count > 0)
            ruleIds.AddRange(await db.Rules.Standing().Where(rule => rule.ProjectId != null && projectIds.Contains(rule.ProjectId.Value)).Select(rule => rule.Id).ToListAsync(cancellationToken));

        if (personIds.Count > 0)
            ruleIds.AddRange(await db.Rules.Standing().Where(rule => rule.PersonId != null && personIds.Contains(rule.PersonId.Value)).Select(rule => rule.Id).ToListAsync(cancellationToken));

        await QueueAsync(ruleIds, cancellationToken);
    }

    public void Forget() => (_things, _ruleIds, _projectIds, _personIds, _fields) = ([], [], [], [], []);

    public async Task QueueUsersAsync(NamedThings things, CancellationToken cancellationToken) =>
        await QueueAsync(await IdsNamingAsync(things, cancellationToken), cancellationToken);

    public async Task QueueUsersOfProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        IQueryable<CustomField> fields = db.CustomFields.Where(field => field.ProjectId == projectId);
        IQueryable<ProjectTag> listings = db.ProjectTags.Where(listing => listing.ProjectId == projectId);
        List<long> ruleIds = await db.Rules.Standing().Where(rule => rule.ProjectId == null && rule.Namings.Any(naming =>
            naming.Thing == RuleThing.Field && fields.Any(field => field.Id == naming.ThingId) || naming.Thing == RuleThing.Tag && listings.Any(listing => listing.TagId == naming.ThingId))).Select(rule => rule.Id).ToListAsync(cancellationToken);
        ruleIds.AddRange(await db.Rules.AskingByName(fields).Select(rule => rule.Id).ToListAsync(cancellationToken));
        long[] formIds = await db.Forms.IgnoreQueryFilters().Where(form => form.ProjectId == projectId).Select(form => form.Id).ToArrayAsync(cancellationToken);
        ruleIds.AddRange(await IdsNamingAsync(new NamedThings(RuleThing.Form, formIds), cancellationToken));
        ruleIds.AddRange(await IdsNamingAsync(new NamedThings(RuleThing.Project, [projectId]), cancellationToken));
        await QueueAsync(ruleIds, cancellationToken);
    }

    public async Task QueueOfProjectAsync(long projectId, CancellationToken cancellationToken) =>
        await QueueAsync(await db.Rules.Standing().Where(rule => rule.ProjectId == projectId).Select(rule => rule.Id).ToListAsync(cancellationToken), cancellationToken);

    public async Task QueueAsync(IEnumerable<long> ruleIds, CancellationToken cancellationToken)
    {
        if (ruleIds.Distinct().ToArray() is { Length: > 0 } ids)
            await jobs.EnqueueAsync(new CheckRules(ids), cancellationToken);
    }

    private Task<List<long>> IdsNamingAsync(NamedThings things, CancellationToken cancellationToken) => db.Rules.Naming(things).Select(rule => rule.Id).ToListAsync(cancellationToken);

    private List<EntityEntry<T>> Entries<T>(Func<EntityEntry<T>, bool> isMeant) where T : class => db.ChangeTracker.TrackedEntries<T>().Where(isMeant).ToList();

    private static bool IsChanged(EntityEntry entry, string property) => entry.State == EntityState.Modified && entry.Property(property).IsModified;

    private void Note(RuleThing thing, IEnumerable<long> ids)
    {
        if (ids.Distinct().ToArray() is { Length: > 0 } noted)
            _things.Add(new NamedThings(thing, noted));
    }
}
