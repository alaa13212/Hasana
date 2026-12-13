using Hasana.Application.Activity;
using Hasana.Application.People;
using Hasana.Domain.Activity;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ITaskActivityService" /> whose history the test sets.</summary>
internal sealed class StubTaskActivityService : ITaskActivityService
{
    private static readonly PersonSummary HUDA = new(7, "هدى الحربي", "huda@alnoor.example");
    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    public List<ActivityView> History { get; } =
    [
        new ActivityView(MONA, StubCommentService.POSTED.AddHours(6), ActivityKind.SubtaskMoved, null, "Outline", null),
        new ActivityView(HUDA, StubCommentService.POSTED.AddHours(5), ActivityKind.Assigned, null, null, MONA),
        new ActivityView(HUDA, StubCommentService.POSTED.AddHours(4), ActivityKind.SubtaskAdded, null, "Outline", null),
        new ActivityView(MONA, StubCommentService.POSTED.AddHours(3), ActivityKind.StatusChanged, "ToDo", "InProgress", null),
        new ActivityView(MONA, StubCommentService.POSTED.AddHours(2), ActivityKind.DescriptionChanged, null, null, null),
        new ActivityView(MONA, StubCommentService.POSTED.AddHours(1), ActivityKind.Renamed, "Sketch", "Sketch the hero", null),
        new ActivityView(MONA, StubCommentService.POSTED, ActivityKind.Created, null, null, null),
    ];

    public List<AgentActionView> ByAgents { get; } = new();

    public List<AgentActivityQuery> AgentQueries { get; } = new();

    public Task<IReadOnlyList<ActivityView>> GetActivityAsync(long taskId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ActivityView>>(History.ToList());

    public Task<IReadOnlyList<AgentActionView>> GetByAgentsAsync(AgentActivityQuery query, CancellationToken cancellationToken)
    {
        AgentQueries.Add(query);
        return Task.FromResult<IReadOnlyList<AgentActionView>>(ByAgents.ToList());
    }
}
