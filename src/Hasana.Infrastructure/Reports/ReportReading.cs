using Hasana.Application.Reports;

namespace Hasana.Infrastructure.Reports;

/// <summary>What a Report counts: the times of its tasks and each asking of its reviews and decisions.</summary>
internal sealed record ReportReading(CycleTimeReading Tasks, IReadOnlyList<ReviewerAsk> Asks, bool IsOfOnePerson)
{
    /// <summary>The reviews and decisions, each once; in a person's own Report each asking of them.</summary>
    public IReadOnlyList<CountedAsk> Reviews { get; } = IsOfOnePerson
        ? Asks.Select(ask => CountedAsk.LastOf([ask])).ToList()
        : Asks.GroupBy(ask => ask.FirstAskId).Select(CountedAsk.Joined).ToList();

    /// <summary>What of it <paramref name="window" /> holds: the tasks completed and the reviews asked then.</summary>
    public CountedWork In(ReportWindow window) => new(Tasks.Times.Where(task => window.Holds(task.CompletedAt)).ToList(), Reviews.Where(ask => window.Holds(ask.Times.AskedAt)).ToList())
    {
        CompletedIds = Tasks.Completed.Where(task => window.Holds(task.CompletedAt)).Select(task => task.Id).ToList(),
        Parts = Tasks.Parts.Where(task => window.Holds(task.CompletedAt)).ToList(),
    };
}
