using Hasana.Application.Activity;
using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     A workspace with an Art team under Studio that Lina leads, with Mona and Huda in it, an Engineering team that Rami leads, with Omar in it, and Mona's Spring release
///     project of Art with one task.
/// </summary>
internal sealed class StudioCast : IAsyncDisposable
{
    public required TestWorkspace Workspace { get; init; }

    public required TestWorkspace.Member Lina { get; init; }

    public required TestWorkspace.Member Mona { get; init; }

    public required TestWorkspace.Member Huda { get; init; }

    public required TestWorkspace.Member Rami { get; init; }

    public required TestWorkspace.Member Omar { get; init; }

    public required long StudioId { get; init; }

    public required long ArtId { get; init; }

    public required long EngineeringId { get; init; }

    public required long ProjectId { get; init; }

    public required long TaskId { get; init; }

    public static async Task<StudioCast> StartAsync(PostgresContainer postgres) => await StartInAsync(await TestWorkspace.StartAsync(postgres));

    /// <summary>Adds the people, the project and its task to <paramref name="workspace" />.</summary>
    public static async Task<StudioCast> StartInAsync(TestWorkspace workspace)
    {
        (Team studio, Team art, Team engineering, Person lina, Person mona, Person huda, Person rami, Person omar) = await workspace.SeedAsync(seed =>
        {
            Team studioTeam = seed.Team("Studio");
            Team artTeam = seed.Team("Art", studioTeam);
            Team engineeringTeam = seed.Team("Engineering");
            return (
                studioTeam,
                artTeam,
                engineeringTeam,
                seed.Person("Lina Haddad", (artTeam, TeamRole.Lead)),
                seed.Person("Mona Al-Saud", (artTeam, TeamRole.Member)),
                seed.Person("Huda Karim", (artTeam, TeamRole.Member)),
                seed.Person("Rami Aziz", (engineeringTeam, TeamRole.Lead)),
                seed.Person("Omar Salem", (engineeringTeam, TeamRole.Member)));
        });
        TestWorkspace.Member monaMember = workspace.MemberFor(mona);
        long project = await monaMember.CreateProjectAsync("Spring release", art.Id);
        long task = await monaMember.QuickAddAsync(project, "Sketch the hero");
        return new StudioCast
        {
            Workspace = workspace,
            Lina = workspace.MemberFor(lina),
            Mona = monaMember,
            Huda = workspace.MemberFor(huda),
            Rami = workspace.MemberFor(rami),
            Omar = workspace.MemberFor(omar),
            StudioId = studio.Id,
            ArtId = art.Id,
            EngineeringId = engineering.Id,
            ProjectId = project,
            TaskId = task,
        };
    }

    /// <summary>What the task's Activity history shows Mona, the last first.</summary>
    public async Task<IReadOnlyList<ActivityView>> HistoryAsync(CancellationToken cancellationToken) =>
        (await Workspace.Server.Api<ITaskActivityService>(Mona.Browser).GetActivityAsync(new TaskActivityQuery { ItemId = TaskId, Mode = FeedMode.All }, cancellationToken)).Items;

    /// <summary>What <paramref name="member" /> is told of <paramref name="kind" /> across every Inbox queue.</summary>
    public async Task<IReadOnlyList<InboxItemView>> ToldAsync(TestWorkspace.Member member, NoticeKind kind, CancellationToken cancellationToken)
    {
        List<InboxItemView> told = [];
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            told.AddRange((await Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, cancellationToken)).Where(item => item.Kind == kind));

        return told;
    }

    public ValueTask DisposeAsync() => Workspace.DisposeAsync();
}
