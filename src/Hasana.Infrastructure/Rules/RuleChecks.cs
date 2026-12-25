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

internal sealed class RuleChecks(HasanaDbContext db, IJobQueue jobs, IRuleUsers users) : IRuleChecks
{
    private List<NamedThings> _things = [];
    private List<long> _ruleIds = [];
    private List<long> _projectIds = [];

    public void Note()
    {
        List<EntityEntry<Section>> sections = Entries<Section>(entry => entry.State == EntityState.Deleted);
        List<EntityEntry<CustomFieldOption>> options = Entries<CustomFieldOption>(entry => entry.State == EntityState.Deleted);
        db.RuleGoneNames.AddRange(sections.Select(entry => new RuleGoneName { Thing = RuleThing.Section, ThingId = entry.Entity.Id, ProjectId = entry.Entity.ProjectId, Name = entry.Entity.Name }));
        db.RuleGoneNames.AddRange(options.Select(entry => new RuleGoneName { Thing = RuleThing.Option, ThingId = entry.Entity.Id, ProjectId = ProjectOf(entry.Entity), Name = entry.Entity.Name }));

        Note(RuleThing.Section, sections.Select(entry => entry.Entity.Id));
        Note(RuleThing.Option, options.Select(entry => entry.Entity.Id));
        Note(RuleThing.Field, Entries<CustomField>(entry => IsChanged(entry, nameof(CustomField.IsOffList))).Select(entry => entry.Entity.Id));
        Note(RuleThing.Tag, Entries<ProjectTag>(entry => entry.State is EntityState.Added or EntityState.Deleted).Select(entry => entry.Entity.TagId));
        Note(RuleThing.Person, Entries<TeamMembership>(entry => entry.State is EntityState.Added or EntityState.Deleted || IsChanged(entry, nameof(TeamMembership.Role))).Select(entry => entry.Entity.PersonId)
            .Concat(Entries<Person>(entry => IsChanged(entry, nameof(Person.DeactivatedAt))).Select(entry => entry.Entity.Id)));
        _ruleIds.AddRange(Entries<Rule>(entry => entry.Entity.IsOn && IsChanged(entry, nameof(Rule.IsOn))).Select(entry => entry.Entity.Id));
        _projectIds.AddRange(Entries<Project>(entry => IsChanged(entry, nameof(Project.CompletedAt))).Select(entry => entry.Entity.Id));
    }

    public async Task QueueNotedAsync(CancellationToken cancellationToken)
    {
        if (_things.Count == 0 && _ruleIds.Count == 0 && _projectIds.Count == 0)
            return;

        (List<NamedThings> things, List<long> ruleIds, List<long> projectIds) = (_things, _ruleIds, _projectIds);
        Forget();
        foreach (NamedThings named in things)
            ruleIds.AddRange((await users.FindAsync(named, cancellationToken)).Select(user => user.Rule.Id));

        if (projectIds.Count > 0)
            ruleIds.AddRange(await db.Rules.Standing().Where(rule => projectIds.Contains(rule.ProjectId)).Select(rule => rule.Id).ToListAsync(cancellationToken));

        await QueueAsync(ruleIds, cancellationToken);
    }

    public void Forget() => (_things, _ruleIds, _projectIds) = ([], [], []);

    public async Task QueueUsersAsync(NamedThings things, CancellationToken cancellationToken) =>
        await QueueAsync((await users.FindAsync(things, cancellationToken)).Select(user => user.Rule.Id), cancellationToken);

    public async Task QueueOfProjectAsync(long projectId, CancellationToken cancellationToken) =>
        await QueueAsync(await db.Rules.Standing().Where(rule => rule.ProjectId == projectId).Select(rule => rule.Id).ToListAsync(cancellationToken), cancellationToken);

    public async Task QueueAsync(IEnumerable<long> ruleIds, CancellationToken cancellationToken)
    {
        if (ruleIds.Distinct().ToArray() is { Length: > 0 } ids)
            await jobs.EnqueueAsync(new CheckRules(ids), cancellationToken);
    }

    /// <summary>The id of the project whose list <paramref name="option" />, about to be removed, is of.</summary>
    private long ProjectOf(CustomFieldOption option) => db.ChangeTracker.Entries<CustomField>().Single(entry => entry.Entity.Id == option.CustomFieldId).Entity.ProjectId;

    private List<EntityEntry<T>> Entries<T>(Func<EntityEntry<T>, bool> isMeant) where T : class => db.ChangeTracker.Entries<T>().Where(isMeant).ToList();

    private static bool IsChanged(EntityEntry entry, string property) => entry.State == EntityState.Modified && entry.Property(property).IsModified;

    private void Note(RuleThing thing, IEnumerable<long> ids)
    {
        if (ids.Distinct().ToArray() is { Length: > 0 } noted)
            _things.Add(new NamedThings(thing, noted));
    }
}
