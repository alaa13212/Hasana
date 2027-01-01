using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Views;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Filtering;

internal sealed class TaskFilterService(HasanaDbContext db, IVisibility visibility, IProjectAccess access, IStaleConditions stale, IValueCounter counter, TimeProvider clock) : ITaskFilterService
{
    /// <summary>How long counting the values of a field may take.</summary>
    private static readonly TimeSpan COUNT_LIMIT = TimeSpan.FromMilliseconds(300);

    public async Task<FilterChoices> GetChoicesAsync(long? projectId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (projectId is { } shown)
            await access.RequireReadAsync(shown, cancellationToken);

        List<FilterChoice> projects = await db.Projects.Where(scope.Projects).OrderBy(project => project.Name).ThenBy(project => project.Id)
            .Select(FilterChoice.FROM_PROJECT)
            .ToListAsync(cancellationToken);
        long[] listIds = projectId is { } one ? [one] : await db.Projects.Where(scope.Projects).Select(project => project.Id).ToArrayAsync(cancellationToken);
        List<PersonSummary> people = (await db.People.AsNoTracking().OrderBy(person => person.Name).ThenBy(person => person.Id).ToListAsync(cancellationToken))
            .Select(PersonSummary.From).ToList();
        List<FilterChoice> teams = await db.Teams.OrderBy(team => team.Name).ThenBy(team => team.Id)
            .Select(FilterChoice.FROM_TEAM)
            .ToListAsync(cancellationToken);
        List<FilterChoice> sections = await db.Sections.Where(section => section.ProjectId == projectId).OrderBy(section => section.Position).ThenBy(section => section.Id)
            .Select(FilterChoice.FromItem<Section>())
            .ToListAsync(cancellationToken);
        List<TagSummary> tags = await db.TagsListedBy(listIds).OrderBy(tag => tag.Name.ToLower()).ThenBy(tag => tag.Id)
            .Select(TagSummary.FROM_TAG)
            .ToListAsync(cancellationToken);
        List<CustomField> fields = await db.CustomFields.AsNoTracking().Include(field => field.Options)
            .Where(field => listIds.Contains(field.ProjectId) && !field.IsOffList)
            .OrderBy(field => field.Position).ThenBy(field => field.Id)
            .ToListAsync(cancellationToken);
        List<FilterChoice> forms = await db.Forms.Where(Form.IsNamedTo(scope)).OrderBy(form => form.Name).ThenBy(form => form.Id)
            .Select(FilterChoice.FromItem<Form>())
            .ToListAsync(cancellationToken);
        return new FilterChoices(people, teams, projectId is null ? projects : [], sections, tags, Merged(fields), forms,
            projectId is { } inside ? await PeopleOfAsync(inside, cancellationToken) : null);
    }

    public async Task<FilterGroup?> MarkUnavailableAsync(FilterGroup? filter, long? projectId, CancellationToken cancellationToken)
    {
        FilterRules.Enforce(filter);
        if (projectId is { } shown)
            await access.RequireReadAsync(shown, cancellationToken);

        await stale.MarkAsync(filter, new ThingBounds(await visibility.GetScopeAsync(cancellationToken), projectId) { IsTaskAnywhere = true }, cancellationToken);
        return filter;
    }

    public async Task<FilterValueCounts> CountValuesAsync(ValueCountForm form, CancellationToken cancellationToken)
    {
        using CancellationTokenSource limit = new(COUNT_LIMIT, clock);
        using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        try
        {
            Project project = await access.RequireReadAsync(form.Page.ProjectId, either.Token);
            RefusalRules.Enforce(form.Page);
            return await counter.CountAsync(project, form, either.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return FilterValueCounts.Unknown;
        }
    }

    /// <summary>The ids of the members of the project with <paramref name="projectId" /> and of whoever a task in it, or a subtask of one, is assigned to.</summary>
    private async Task<HashSet<long>> PeopleOfAsync(long projectId, CancellationToken cancellationToken)
    {
        IQueryable<long> inProject = db.TaskIdsReadThrough(projectId);
        return await db.ProjectMembers.Where(member => member.ProjectId == projectId).Select(member => member.PersonId)
            .Union(db.Tasks.Where(task => task.AssigneeId != null && inProject.Contains(task.Id)).Select(task => task.AssigneeId!.Value))
            .ToHashSetAsync(cancellationToken);
    }

    /// <summary>The fields of one name, case ignored, and kind as one, with the option names of all of them.</summary>
    private static List<FilterCustomField> Merged(IEnumerable<CustomField> fields) => fields
        .GroupBy(field => (Name: field.Name.ToLowerInvariant(), field.Kind))
        .Select(group => new FilterCustomField(
            group.First().Name,
            group.Key.Kind,
            group.SelectMany(field => field.Options.OrderBy(option => option.Position)).Select(option => option.Name).DistinctBy(name => name.ToLowerInvariant()).ToList()))
        .OrderBy(field => field.Name, StringComparer.OrdinalIgnoreCase)
        .ToList();
}
