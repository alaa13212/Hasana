namespace Hasana.Infrastructure.Reports;

/// <summary>What a Report covers and what of it <paramref name="Counted" /> holds of its days.</summary>
internal readonly record struct GroupedWork(ReportedWork Work, CountedWork Counted)
{
    /// <summary>The ids of the first ask of each review or decision counted, or of each ask in a person's own Report.</summary>
    public long[] AskIds => Counted.Reviews.Select(ask => ask.Times.Id).ToArray();

    /// <summary>The ids of the tasks completed in those days.</summary>
    public long[] CompletedIds => Counted.CompletedIds.ToArray();

    /// <summary>Those of <see cref="CompletedIds" /> and of the tasks whose reviews and decisions are counted.</summary>
    public long[] TaskIds => Counted.CompletedIds.Union(Counted.Reviews.Select(ask => ask.TaskId)).ToArray();
}
