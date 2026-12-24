using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectReaders(HasanaDbContext db) : IProjectReaders
{
    public async Task<IReadOnlySet<long>> AmongAsync(Project project, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken)
    {
        ProjectReadings readings = await ReadChangedAsync(new ReadingRequest([project.Id], personIds), cancellationToken);
        return personIds.Where(personId => readings.IsReader(project.Id, personId)).ToHashSet();
    }

    public async Task<IReadOnlyList<Person>> AllAsync(Project project, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        bool isPublic = project.Visibility == ItemVisibility.Public;
        return await db.People.AsNoTracking()
            .Where(person => person.DeactivatedAt == null)
            .Where(new ReaderConditions<Person>(
                person => person.IsWorkspaceAdmin,
                _ => isPublic,
                db.WorksOnProjectsOf(project.TeamId, tree),
                person => db.ProjectMembers.Any(member => member.ProjectId == project.Id && member.PersonId == person.Id)).MayRead)
            .ToListAsync(cancellationToken);
    }

    public async Task<ProjectReadings> ReadChangedAsync(ReadingRequest request, CancellationToken cancellationToken) => new(new ReadingFacts
    {
        Tree = await db.ReadChangedTeamTreeAsync(cancellationToken),
        Projects = await ProjectsOf(request).ToListAsync(cancellationToken),
        People = await PeopleOf(request).ToListAsync(cancellationToken),
        Memberships = await db.ReadMembershipsAsync(request.PersonIds, cancellationToken),
        Members = await MembersOf(request).ToListAsync(cancellationToken),
    });

    public async Task<ProjectReadings> ReadSavedAsync(ReadingRequest request, CancellationToken cancellationToken) => new(new ReadingFacts
    {
        Tree = await db.ReadTeamTreeAsync(cancellationToken),
        Projects = await ProjectsOf(request).ToListAsync(cancellationToken),
        People = await PeopleOf(request).AsNoTracking().ToListAsync(cancellationToken),
        Memberships = await db.TeamMemberships.AsNoTracking().Where(membership => request.PersonIds.Contains(membership.PersonId)).ToListAsync(cancellationToken),
        Members = await MembersOf(request).ToListAsync(cancellationToken),
    });

    private IQueryable<Project> ProjectsOf(ReadingRequest request) => db.Projects.AsNoTracking().IgnoreQueryFilters().Where(project => request.ProjectIds.Contains(project.Id));

    private IQueryable<Person> PeopleOf(ReadingRequest request) => db.People.Where(person => request.PersonIds.Contains(person.Id));

    private IQueryable<ProjectMember> MembersOf(ReadingRequest request) =>
        db.ProjectMembers.AsNoTracking().Where(member => request.ProjectIds.Contains(member.ProjectId) && request.PersonIds.Contains(member.PersonId));
}
