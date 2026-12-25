using Hasana.Application.Mentions;
using Hasana.Domain;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Mentions;

/// <summary>What a person may mention: all they may read but deactivated people and archived projects.</summary>
internal sealed class MentionableItems
{
    private static readonly WorkStatus[] CLOSED = Enum.GetValues<WorkStatus>().Where(status => status.IsClosed()).ToArray();

    private readonly Dictionary<MentionKind, IQueryable<MentionCandidate>> _byKind;

    public IQueryable<MentionCandidate> Tasks => _byKind[MentionKind.Task];

    /// <summary>The items of every kind but tasks, one query for each kind.</summary>
    public IEnumerable<IQueryable<MentionCandidate>> Others => _byKind.Where(items => items.Key != MentionKind.Task).Select(items => items.Value);

    /// <summary>What the person with <paramref name="scope" /> may mention while they write in the project with <paramref name="projectId" />, or in none.</summary>
    public MentionableItems(HasanaDbContext db, ReadScope scope, long? projectId) => _byKind = new Dictionary<MentionKind, IQueryable<MentionCandidate>>
    {
        [MentionKind.Person] = CandidatesOf(db.People.Where(person => person.DeactivatedAt == null), MentionKind.Person),
        [MentionKind.Team] = CandidatesOf(db.Teams.Where(team => team.RetiredAt == null), MentionKind.Team),
        [MentionKind.Project] = CandidatesOf(db.Projects.Where(scope.Projects).Where(Project.IsActive), MentionKind.Project),
        [MentionKind.Portfolio] = CandidatesOf(db.Portfolios.Where(scope.Portfolios), MentionKind.Portfolio),
        [MentionKind.Task] = db.Tasks.Where(scope.Tasks).Select(task => new MentionCandidate
        {
            Kind = MentionKind.Task,
            Id = task.Id,
            Name = task.Name,
            SearchText = task.NameSearchText,
            IsClosed = CLOSED.Contains(task.Status),
            IsPreferred = task.ProjectId == projectId || task.Homes.Any(home => home.ProjectId == projectId),
        }),
    };

    /// <summary>The items of <paramref name="kind" />, which is no attachment.</summary>
    public IQueryable<MentionCandidate> Of(MentionKind kind) => _byKind[kind];

    /// <summary>The first items <paramref name="links" /> point at that the person may mention, as many as a menu lists, in the same order.</summary>
    public async Task<IReadOnlyList<MentionCandidate>> FirstOfAsync(IReadOnlyList<MentionLink> links, CancellationToken cancellationToken)
    {
        List<IQueryable<MentionCandidate>> linked = links.Select(link => link.Kind).Distinct().Where(_byKind.ContainsKey).Select(kind =>
        {
            long[] ids = links.IdsOf(kind);
            return _byKind[kind].Where(item => ids.Contains(item.Id));
        }).ToList();
        if (linked.Count == 0)
            return [];

        Dictionary<MentionLink, MentionCandidate> found = await linked.Aggregate(Queryable.Concat).ToDictionaryAsync(item => item.Link, cancellationToken);
        return links.Where(found.ContainsKey).Take(MentionSuggestForm.MAX_COUNT).Select(link => found[link]).ToList();
    }

    private static IQueryable<MentionCandidate> CandidatesOf<T>(IQueryable<T> items, MentionKind kind) where T : class, INamed, ISearchable =>
        items.Select(item => new MentionCandidate { Kind = kind, Id = item.Id, Name = item.Name, SearchText = item.SearchText, IsClosed = false, IsPreferred = false });
}
