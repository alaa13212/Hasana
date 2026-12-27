using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     A workspace with Mona and Sara in an Art team that Lina leads, Omar in an Engineering team that Tariq leads, Huda, and Mona's Private Reorganisation project of Art with one task.
/// </summary>
internal sealed class ReorganisationCast : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public required TestWorkspace Workspace { get; init; }

    public required TestWorkspace.Member Mona { get; init; }

    /// <summary>Lina Haddad, the Art lead.</summary>
    public required TestWorkspace.Member Lina { get; init; }

    public required TestWorkspace.Member Sara { get; init; }

    public required TestWorkspace.Member Omar { get; init; }

    /// <summary>Tariq Mansour, the Engineering lead.</summary>
    public required TestWorkspace.Member EngLead { get; init; }

    /// <summary>Huda Karim, in Art unless the cast started without a team for her.</summary>
    public required TestWorkspace.Member Huda { get; init; }

    public required long ArtId { get; init; }

    public required long EngineeringId { get; init; }

    public required long ProjectId { get; init; }

    public required long TaskId { get; init; }

    /// <summary>Starts the cast with Huda in Art in the role <paramref name="hudaRole" />, or in no team when it is null.</summary>
    public static async Task<ReorganisationCast> StartAsync(PostgresContainer postgres, TeamRole? hudaRole = TeamRole.Member) => await FillAsync(await TestWorkspace.StartAsync(postgres), hudaRole);

    /// <summary>As <see cref="StartAsync" /> with Huda a Member of Art, on a database of its own, for tests that wait for its locks.</summary>
    public static async Task<ReorganisationCast> StartAloneAsync(PostgresContainer postgres) => await FillAsync(await TestWorkspace.StartAloneAsync(postgres), TeamRole.Member);

    /// <summary>A deliverable named <paramref name="name" /> asked of Engineering, for Tariq to route to Omar, and of <paramref name="alsoAsked" /> directly.</summary>
    public DeliverableForm ThroughTariqToOmar(string name, params TestWorkspace.Member[] alsoAsked) =>
        new() { Name = name, TeamId = EngineeringId, ReviewerIds = alsoAsked.Select(reviewer => reviewer.Id).ToList() };

    /// <summary>Mona requests approval of the task for <paramref name="deliverables" />, then Tariq routes to Omar each one asked of Engineering.</summary>
    public async Task RequestApprovalAsync(params DeliverableForm[] deliverables)
    {
        await Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = TaskId, Deliverables = deliverables.ToList() }, Ct);
        await RouteToOmarAsync(deliverables.Select(deliverable => deliverable.TeamId == EngineeringId).ToList());
    }

    /// <summary>Tariq routes to Omar each deliverable of the request, in order, that <paramref name="isRouted" /> marks.</summary>
    public async Task RouteToOmarAsync(IReadOnlyList<bool> isRouted)
    {
        if (!isRouted.Contains(true))
            return;

        TaskDetail detail = await Mona.Tasks.GetTaskAsync(TaskId, Ct);
        for (int index = 0; index < isRouted.Count; index++)
        {
            if (isRouted[index])
                await EngLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = TaskId, DeliverableId = detail.Review!.Deliverables[index].Id, TargetId = Omar.Id }, Ct);
        }
    }

    public ValueTask DisposeAsync() => Workspace.DisposeAsync();

    private static async Task<ReorganisationCast> FillAsync(TestWorkspace workspace, TeamRole? hudaRole)
    {
        (Team art, Team engineering, Person mona, Person lina, Person sara, Person omar, Person engLead, Person huda) = await workspace.SeedAsync(seed =>
        {
            Team artTeam = seed.Team("Art");
            Team engineeringTeam = seed.Team("Engineering");
            return (
                artTeam,
                engineeringTeam,
                seed.Person("Mona Al-Saud", (artTeam, TeamRole.Member)),
                seed.Person("Lina Haddad", (artTeam, TeamRole.Lead)),
                seed.Person("Sara Nasser", (artTeam, TeamRole.Member)),
                seed.Person("Omar Salem", (engineeringTeam, TeamRole.Member)),
                seed.Person("Tariq Mansour", (engineeringTeam, TeamRole.Lead)),
                hudaRole is { } role ? seed.Person("Huda Karim", (artTeam, role)) : seed.Person("Huda Karim"));
        });
        TestWorkspace.Member monaMember = workspace.MemberFor(mona);
        long project = await monaMember.CreateProjectAsync("Reorganisation", (art.Id, ItemVisibility.Private));
        long task = await monaMember.QuickAddAsync(project, "Sketch the hero");
        return new ReorganisationCast
        {
            Workspace = workspace,
            Mona = monaMember,
            Lina = workspace.MemberFor(lina),
            Sara = workspace.MemberFor(sara),
            Omar = workspace.MemberFor(omar),
            EngLead = workspace.MemberFor(engLead),
            Huda = workspace.MemberFor(huda),
            ArtId = art.Id,
            EngineeringId = engineering.Id,
            ProjectId = project,
            TaskId = task,
        };
    }
}
