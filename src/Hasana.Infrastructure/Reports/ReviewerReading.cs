using Hasana.Application.Reports;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Reports;

/// <summary>An ask as the database tells it, with its task, the first ask of its review or decision and whom it was made of.</summary>
internal readonly record struct ReviewerReading(long TaskId, long FirstAskId, AskTimes Times, ReviewerReadout Asked)
{
    /// <summary>The ask under the reviewer the reader sees it by.</summary>
    public ReviewerAsk ToAsk() => new(Reviewer.From(Asked), FirstAskId, Times, TaskId) { Asked = Reviewer.NamedFrom(Asked) };
}
