using System.Linq.Expressions;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class RuleQueryExtensions
{
    /// <summary>The Rules nobody deleted.</summary>
    public static IQueryable<Rule> Standing(this IQueryable<Rule> rules) => rules.Where(rule => rule.RemovedAt == null);

    /// <summary>The Rules that run: switched on, and neither in a completed project nor of a deactivated person.</summary>
    public static IQueryable<Rule> Running(this IQueryable<Rule> rules) =>
        rules.Standing().Where(rule => rule.IsOn && (rule.ProjectId == null || rule.Project!.CompletedAt == null) && (rule.PersonId == null || rule.Person!.DeactivatedAt == null));

    /// <summary>The Rules nobody deleted that belong to <paramref name="holder" />.</summary>
    public static IQueryable<Rule> Of(this IQueryable<Rule> rules, RuleHolder holder)
    {
        (long? projectId, long? teamId, long? personId) = holder;
        return rules.Standing().Where(rule => rule.ProjectId == projectId && rule.TeamId == teamId && rule.PersonId == personId);
    }

    /// <summary>The Rules nobody deleted that belong to a project or an Intake.</summary>
    public static IQueryable<Rule> OfProjectsAndIntakes(this IQueryable<Rule> rules) => rules.Standing().Where(rule => rule.ProjectId != null || rule.TeamId != null);

    /// <summary>The Rules nobody deleted that name any of <paramref name="things" />.</summary>
    public static IQueryable<Rule> Naming(this IQueryable<Rule> rules, NamedThings things)
    {
        (RuleThing thing, long[] ids) = (things.Thing, things.Ids.ToArray());
        return rules.Standing().Where(rule => rule.Namings.Any(naming => naming.Thing == thing && ids.Contains(naming.ThingId)));
    }

    /// <summary>The Rules nobody deleted that name one of the teams with <paramref name="teamIds" /> or assign someone in it, but those of their own Intakes.</summary>
    public static IQueryable<Rule> UsingTeams(this IQueryable<Rule> rules, IReadOnlyList<long> teamIds) => rules.Standing()
        .Where(rule => rule.TeamId == null || !teamIds.Contains(rule.TeamId.Value))
        .Where(rule => rule.Namings.Any(naming => naming.Thing == RuleThing.Team && teamIds.Contains(naming.ThingId)) || rule.Seats.Any(seat => seat.TeamId != null && teamIds.Contains(seat.TeamId.Value)));

    /// <summary>The Rules nobody deleted whose trigger or conditions name any of <paramref name="things" />.</summary>
    public static IQueryable<Rule> NeedingToRun(this IQueryable<Rule> rules, NamedThings things)
    {
        (RuleThing thing, long[] ids) = (things.Thing, things.Ids.ToArray());
        return rules.Standing().Where(rule => rule.Namings.Any(naming => naming.Thing == thing && naming.IsNeededToRun && ids.Contains(naming.ThingId)));
    }

    /// <summary>The Rules of Intakes and people nobody deleted whose conditions ask by name for any of <paramref name="fields" />.</summary>
    public static IQueryable<Rule> AskingByName(this IQueryable<Rule> rules, IQueryable<CustomField> fields) =>
        rules.Standing().Where(rule => rule.FieldNamings.Any(naming => fields.Any(field => field.Kind == naming.Kind && field.Name.ToLower() == naming.Name)));

    /// <summary>The Rules of Intakes and people nobody deleted whose conditions ask for a Custom field of <paramref name="kind" /> by one of <paramref name="names" />, lower-cased.</summary>
    public static IQueryable<Rule> AskingByName(this IQueryable<Rule> rules, CustomFieldKind kind, IEnumerable<string> names)
    {
        string[] meant = names.Distinct().ToArray();
        return rules.Standing().Where(rule => rule.FieldNamings.Any(naming => naming.Kind == kind && meant.Contains(naming.Name)));
    }

    /// <summary>
    ///     The Custom fields that conditions of the Rules with <paramref name="ruleIds" /> ask for by name and whose name the reader with <paramref name="scope" /> may know, by the id of the Rule: the
    ///     reader may read, or could read when it was purged, a project that has a field called so or one of the fields that the name is or was of.
    /// </summary>
    public static async Task<ILookup<long, NamedField>> ReadKnownFieldNamesAsync(this HasanaDbContext db, ReadScope scope, IReadOnlyCollection<long> ruleIds, CancellationToken cancellationToken)
    {
        IQueryable<CustomField> fields = db.CustomFields.Where(field => db.Projects.IgnoreQueryFilters().Where(scope.Projects).Any(project => project.Id == field.ProjectId));
        IQueryable<RuleGoneName> purged = db.RuleGoneNames.Where(name => name.Thing == RuleThing.Field && db.RuleGoneProjects.Where(scope.GoneProjects).Any(project => project.ProjectId == name.ProjectId));
        return (await db.RuleFieldNamings.Where(naming => ruleIds.Contains(naming.RuleId)
                                                          && (fields.Any(field => field.Kind == naming.Kind && field.Name.ToLower() == naming.Name || naming.FieldIds.Contains(field.Id))
                                                              || purged.Any(name => naming.FieldIds.Contains(name.ThingId))))
            .Select(naming => new { naming.RuleId, naming.Name, naming.Kind }).ToListAsync(cancellationToken)).ToLookup(naming => naming.RuleId, naming => new NamedField(naming.Name, naming.Kind));
    }

    /// <summary>Those of <paramref name="names" />, lower-cased, that Custom fields of projects in <paramref name="scope" /> have, with their kinds.</summary>
    public static async Task<IReadOnlySet<NamedField>> ReadFieldNamesAsync(this HasanaDbContext db, ReadScope scope, IReadOnlyCollection<string> names, CancellationToken cancellationToken)
    {
        IQueryable<Project> readable = db.Projects.IgnoreQueryFilters().Where(scope.Projects);
        return (await db.CustomFields.Where(field => names.Contains(field.Name.ToLower()) && readable.Any(project => project.Id == field.ProjectId))
            .Select(field => new { field.Name, field.Kind }).Distinct().ToListAsync(cancellationToken)).Select(field => new NamedField(field.Name, field.Kind)).ToHashSet();
    }

    /// <summary>
    ///     Keeps the Custom fields called as <paramref name="fields" />, in whichever project, from being renamed or purged until the open transaction ends, waiting for a change that is being
    ///     made; others may hold them the same way meanwhile.
    /// </summary>
    public static async Task HoldFieldsNamedAsync(this HasanaDbContext db, IEnumerable<NamedField> fields, CancellationToken cancellationToken)
    {
        if (fields.Select(field => field.Name).Distinct().ToList() is { Count: > 0 } names)
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM custom_fields WHERE lower(name) = ANY({names}) ORDER BY id FOR SHARE", cancellationToken);
    }

    /// <summary>The Custom fields on the list of a project that is not deleted.</summary>
    public static IQueryable<CustomField> OfferedFields(this HasanaDbContext db) => db.CustomFields.Where(field => !field.IsOffList && db.Projects.Any(project => project.Id == field.ProjectId));

    /// <summary>Those of <paramref name="tasks" /> that wait in the Intake of the team with <paramref name="teamId" /> and that its Rules are about, subtasks among them if <paramref name="canRunOnSubtasks" />.</summary>
    public static IQueryable<TaskItem> WaitingIn(this IQueryable<TaskItem> tasks, long teamId, bool canRunOnSubtasks) =>
        tasks.Where(TaskItem.IS_IN_INTAKE).Where(task => task.AssigneeTeamId == teamId && (canRunOnSubtasks || task.ParentId == null));

    /// <summary>Whether a task is not assigned to the person with <paramref name="personId" />, or was given to them last by someone other than a Rule.</summary>
    public static Expression<Func<TaskItem, bool>> IsNotGivenByRuleTo(this HasanaDbContext db, long personId)
    {
        IReadOnlyList<ActivityKind> kinds = ActivityKindExtensions.GIVING_KINDS;
        return task => task.AssigneeId != personId
                       || db.TaskActivities.Where(entry => entry.TaskId == task.Id && entry.TargetId == personId && kinds.Contains(entry.Kind))
                           .OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id).Select(entry => entry.RuleId).FirstOrDefault() == null;
    }

    /// <summary>
    ///     The tasks the Rules of each project are about: those the project lists itself or, for Rules that run on subtasks, those below them too. Take it into a local variable before
    ///     using it inside another query, which cannot translate the call.
    /// </summary>
    public static IQueryable<RuleListing> RuleListings(this HasanaDbContext db) =>
        db.TaskHomes.Select(home => new RuleListing { TaskId = home.TaskId, ProjectId = home.ProjectId, CanRunOnSubtasks = false })
            .Concat(db.TaskListings().Select(listing => new RuleListing { TaskId = listing.TaskId, ProjectId = listing.ProjectId, CanRunOnSubtasks = true }));

    /// <summary>Whether a Rule is about the task with <paramref name="taskId" />, as <see cref="RuleListings" /> says.</summary>
    public static Expression<Func<Rule, bool>> IsForTask(this HasanaDbContext db, long taskId)
    {
        IQueryable<RuleListing> listings = db.RuleListings().Where(listing => listing.TaskId == taskId);
        return rule => listings.Any(listing => listing.ProjectId == rule.ProjectId && listing.CanRunOnSubtasks == rule.CanRunOnSubtasks);
    }

    /// <summary>Those of the Rules with <paramref name="ruleIds" /> of an Intake, of a project the reader with <paramref name="scope" /> may read or of the reader themselves, deleted Rules too.</summary>
    public static async Task<IReadOnlySet<long>> ReadKnownRulesAsync(this HasanaDbContext db, ReadScope scope, IEnumerable<long?> ruleIds, CancellationToken cancellationToken)
    {
        long[] ids = ruleIds.OfType<long>().Distinct().ToArray();
        if (ids.Length == 0)
            return new HashSet<long>();

        IQueryable<long> readable = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return (await db.Rules.Where(rule => ids.Contains(rule.Id) && (rule.TeamId != null || rule.PersonId == scope.PersonId || rule.ProjectId != null && readable.Contains(rule.ProjectId!.Value))).Select(rule => rule.Id).ToListAsync(cancellationToken)).ToHashSet();
    }
}
