using Hasana.Domain.Reviews;

namespace Hasana.Application.Reports;

/// <summary>One asking a reviewer table counts, on the task with <paramref name="TaskId" />: whom it stands under, the first ask of its review or decision, and its times.</summary>
public readonly record struct ReviewerAsk(Reviewer Reviewer, long FirstAskId, AskTimes Times, long TaskId)
{
    /// <summary>Whom it was made of, by name also when they are a Former member; null for a person whose figures the reader may not see.</summary>
    public Reviewer? Asked { get; init; }
}
