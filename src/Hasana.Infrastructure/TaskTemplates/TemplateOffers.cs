using Hasana.Application.TaskTemplates;
using Hasana.Application.Visibility;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TemplateOffers(HasanaDbContext db, IProjectAccess access, IVisibility visibility) : ITemplateOffers
{
    public async Task<TemplateOffer> ReadAsync(TemplatePartIds ids, ProjectTemplate? own, CancellationToken cancellationToken)
    {
        (IReadOnlyCollection<long> projectIds, IReadOnlyCollection<long> fieldIds, IReadOnlyCollection<long> tagIds, IReadOnlyCollection<long> personIds) = ids;
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Dictionary<long, CustomField> fields = await db.CustomFields.AsNoTracking().WithOptions<CustomField, CustomFieldOption>()
            .Where(field => fieldIds.Contains(field.Id)).ToDictionaryAsync(field => field.Id, cancellationToken);
        List<ProjectTag> listings = await db.ProjectTags.AsNoTracking().Where(listing => tagIds.Contains(listing.TagId)).ToListAsync(cancellationToken);
        HashSet<long> named = [.. projectIds, .. fields.Values.Select(field => field.ProjectId), .. listings.Select(listing => listing.ProjectId)];
        Dictionary<long, Project> projects = await db.Projects.AsNoTracking().Where(scope.Projects).Where(project => named.Contains(project.Id)).ToDictionaryAsync(project => project.Id, cancellationToken);
        List<long> activeIds = await db.People.Where(person => personIds.Contains(person.Id) && person.DeactivatedAt == null).Select(person => person.Id).ToListAsync(cancellationToken);
        if (own is not null)
        {
            projects[ProjectTemplate.NEW_PROJECT_ID] = new Project { Id = ProjectTemplate.NEW_PROJECT_ID, Name = own.Name, TeamId = own.TeamId, Kind = own.Kind };
            listings.AddRange(own.Tags.Select(tag => new ProjectTag { ProjectId = ProjectTemplate.NEW_PROJECT_ID, TagId = tag.TagId }));
            foreach (CustomField field in own.OwnFields())
                fields[field.Id] = field;
        }

        return new TemplateOffer
        {
            ReadableProjects = projects,
            WorkedTeamIds = await access.WorkedAmongAsync(projects.Values.Select(project => project.TeamId).Distinct(), cancellationToken),
            Fields = fields,
            TagListings = listings.ToLookup(listing => listing.TagId, listing => listing.ProjectId),
            ActivePersonIds = activeIds.ToHashSet(),
        };
    }

    public async Task<IReadOnlySet<TemplateAssignee>> ReadAssignableAsync(IReadOnlyList<TemplateAssignee> people, CancellationToken cancellationToken)
    {
        long[] personIds = people.Select(assignee => assignee.PersonId!.Value).ToArray();
        var seats = await db.TeamMemberships.Where(seat => personIds.Contains(seat.PersonId) && seat.Role != TeamRole.Guest && seat.Person.DeactivatedAt == null && seat.Team.RetiredAt == null)
            .Select(seat => new { seat.PersonId, seat.TeamId }).ToListAsync(cancellationToken);
        return seats.Select(seat => TemplateAssignee.Person(seat.PersonId, seat.TeamId)).ToHashSet();
    }
}
