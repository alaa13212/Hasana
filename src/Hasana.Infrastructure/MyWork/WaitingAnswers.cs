namespace Hasana.Infrastructure.MyWork;

/// <summary>What is waited for on some tasks, with the people asked to act for each team it is asked of.</summary>
internal sealed class WaitingAnswers(IEnumerable<WaitingAnswer> answers, IReadOnlyDictionary<long, long[]> routers)
{
    private readonly ILookup<long, WaitingAnswer> _ofTask = answers.ToLookup(answer => answer.TaskId);

    public IEnumerable<WaitingAnswer> All => _ofTask.SelectMany(ofTask => ofTask);

    /// <summary>Whether the person with <paramref name="personId" /> owes an answer on the task with <paramref name="taskId" />.</summary>
    public bool IsOwed(long personId, long taskId) => OwedBy(personId, taskId).Any();

    /// <summary>The people who newly owe what <paramref name="asks" /> ask for, each with its task.</summary>
    public IEnumerable<NewlyAsked> NewlyAskedBy(IEnumerable<NewAsk> asks) =>
        from ask in asks
        let itemId = ask.ItemId()
        from answer in All
        where answer.Kind == ask.Kind && answer.ItemId == itemId
        from personId in ask.IsOfRouters ? answer.OnlyRoutingIn(routers) : answer.OwersIn(routers)
        where ask.PersonId is null || ask.PersonId == personId
        select new NewlyAsked(personId, answer.TaskId);

    /// <summary>Those waited for on the task with <paramref name="taskId" /> from the person with <paramref name="personId" />.</summary>
    public IEnumerable<WaitingAnswer> OwedBy(long personId, long taskId) => _ofTask[taskId].Where(answer => answer.IsOwedBy(personId, routers));

    /// <summary>The people who owe an answer on the task with <paramref name="taskId" />, each once.</summary>
    public IEnumerable<long> OwersOn(long taskId) => _ofTask[taskId].SelectMany(answer => answer.OwersIn(routers)).Distinct();

    /// <summary>The leads something stalled on the task with <paramref name="taskId" /> is left to, each once.</summary>
    public IReadOnlyCollection<long> StallLeadsOn(long taskId) => _ofTask[taskId].Select(answer => answer.StallLeadId).OfType<long>().ToHashSet();

    /// <summary><paramref name="taskIds" />, each with an answer waited for, the one asked last first.</summary>
    public IReadOnlyList<long> LastAskedFirst(IEnumerable<long> taskIds) =>
        taskIds.OrderByDescending(taskId => _ofTask[taskId].Max(answer => answer.AskedAt)).ThenByDescending(taskId => taskId).ToList();
}
