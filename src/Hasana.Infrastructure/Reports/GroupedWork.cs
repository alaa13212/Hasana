using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Reports;

/// <summary>What a Report covers and what of it <paramref name="Counted" /> holds of the days of <paramref name="Window" />.</summary>
internal readonly record struct GroupedWork(ReportedWork Work, ReportWindow Window, CountedWork Counted)
{
    /// <summary>The first ask of each review or decision counted, or each ask in a person's own Report.</summary>
    public IQueryable<RoundAsk> Asks => Work.Asks.AskedIn(Window.Start, Window.End);

    /// <summary>The ids of the tasks completed in those days, among them a few not counted, such as those whose start Hasana did not see.</summary>
    public IQueryable<long> CompletedIds => new CompletedWork(Work.Tasks, Window.Start, Window.End).Completed.Select(task => task.Id);

    /// <summary>Those of <see cref="CompletedIds" /> and of the tasks whose reviews and decisions are counted.</summary>
    public IQueryable<long> TaskIds => CompletedIds.Union(Asks.Select(ask => ask.TaskId));
}
