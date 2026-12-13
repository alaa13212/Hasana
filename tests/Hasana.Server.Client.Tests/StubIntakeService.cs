using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IIntakeService" /> whose groups the test sets.</summary>
internal sealed class StubIntakeService : IIntakeService
{
    public List<IntakeGroup> Groups { get; } =
    [
        new IntakeGroup(1, "Art",
        [
            new IntakeRow(21, "Set up the rig", WorkStatus.ToDo, new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example"),
                new PersonSummary(7, "Huda Karim", "huda@alnoor.example")),
        ], []),
        new IntakeGroup(2, "Characters", [], []),
    ];

    public List<OriginalChoice> Originals { get; } = [new OriginalChoice(31, "Rig the hero")];

    public List<AskRequesterForm> Questions { get; } = new();

    public List<DeclineForm> Declines { get; } = new();

    public List<MergeDuplicateForm> Merges { get; } = new();

    public List<SendToTeamForm> Forwards { get; } = new();

    public List<long> Claims { get; } = new();

    /// <summary>What a claim is refused for; null to accept it.</summary>
    public Refusal? ClaimRefusal { get; set; }

    public Task<IReadOnlyList<IntakeGroup>> GetIntakeAsync(long teamId, CancellationToken cancellationToken) =>
        teamId == Groups[0].TeamId ? Task.FromResult<IReadOnlyList<IntakeGroup>>(Groups.ToList()) : throw new RefusedException(Refusal.UnknownTeam);

    public Task AskRequesterAsync(AskRequesterForm form, CancellationToken cancellationToken) => Keep(Questions, new AskRequesterForm { TaskId = form.TaskId, Question = form.Question });

    public Task DeclineAsync(DeclineForm form, CancellationToken cancellationToken) => Keep(Declines, new DeclineForm { TaskId = form.TaskId, Reason = form.Reason });

    public Task<IReadOnlyList<OriginalChoice>> GetOriginalsAsync(long taskId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OriginalChoice>>(Originals.ToList());

    public Task MergeAsync(MergeDuplicateForm form, CancellationToken cancellationToken) => Keep(Merges, form);

    public Task ForwardAsync(SendToTeamForm form, CancellationToken cancellationToken) => Keep(Forwards, new SendToTeamForm { TaskId = form.TaskId, TeamId = form.TeamId });

    public Task ClaimAsync(long taskId, CancellationToken cancellationToken) =>
        ClaimRefusal is { } refusal ? throw new RefusedException(refusal) : Keep(Claims, taskId);

    private static Task Keep<T>(List<T> sent, T one)
    {
        sent.Add(one);
        return Task.CompletedTask;
    }
}
