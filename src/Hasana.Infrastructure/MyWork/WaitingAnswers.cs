namespace Hasana.Infrastructure.MyWork;

/// <summary>What is waited for on some tasks, with the people asked to act for each team it is asked of.</summary>
internal sealed class WaitingAnswers(IEnumerable<WaitingAnswer> answers, IReadOnlyDictionary<long, long[]> routers)
{
    private readonly ILookup<long, WaitingAnswer> _ofTask = answers.ToLookup(answer => answer.TaskId);

    public IEnumerable<WaitingAnswer> All => _ofTask.SelectMany(ofTask => ofTask);

    /// <summary>Whether the person with <paramref name="personId" /> owes an answer on the task with <paramref name="taskId" />.</summary>
    public bool IsOwed(long personId, long taskId) => _ofTask[taskId].Any(answer => answer.IsOwedBy(personId, routers));

    /// <summary><paramref name="taskIds" />, each with an answer waited for, the one asked last first.</summary>
    public IReadOnlyList<long> LastAskedFirst(IEnumerable<long> taskIds) =>
        taskIds.OrderByDescending(taskId => _ofTask[taskId].Max(answer => answer.AskedAt)).ThenByDescending(taskId => taskId).ToList();
}
