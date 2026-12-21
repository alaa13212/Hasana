using Hasana.Application.Tasks;
using Hasana.Application.Workload;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Workload;

/// <summary>A Workload the caller may open: its team or portfolio, that one's name, and the ids of the projects in its view that the caller may read.</summary>
internal abstract class WorkloadOpeningBase(HasanaDbContext db, WorkloadScope scope, string name, IQueryable<long> viewedProjectIds)
{
    public WorkloadScope Scope => scope;

    public string Name => name;

    public IQueryable<long> ViewedProjectIds => viewedProjectIds;

    /// <summary>The teams whose Intake the Workload shows, whose waiting tasks it moves.</summary>
    public abstract IReadOnlyCollection<long> IntakeTeamIds { get; }

    /// <summary>Whether the caller triages the Intake of each team in <see cref="IntakeTeamIds" />, or claims from it, by team id.</summary>
    public abstract IReadOnlyDictionary<long, TriageRights> Triage { get; }

    protected HasanaDbContext Db => db;

    /// <summary>The groups of the Workload, each with who has a row in it.</summary>
    public abstract Task<IReadOnlyList<SeatedPeople>> ReadSeatedAsync(CancellationToken cancellationToken);

    /// <summary>The ids of the teams the Workload shows a group of.</summary>
    public abstract Task<long[]> ReadGroupTeamIdsAsync(CancellationToken cancellationToken);


    /// <summary>The open, dated tasks assigned to an active person in a team that a project in the view lists.</summary>
    protected IQueryable<TaskItem> HeldTasks()
    {
        IQueryable<long> viewed = ViewedProjectIds;
        IQueryable<TaskListing> listings = Db.TaskListings();
        return Db.Tasks.AsNoTracking().WhereHeld().Where(task => listings.Any(listing => listing.TaskId == task.Id && viewed.Contains(listing.ProjectId)));
    }
}
