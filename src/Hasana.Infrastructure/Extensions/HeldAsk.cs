using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Extensions;

/// <summary>An ask and the id of the team that has its task, or had it when the review or decision ended; the owning project's for a task with no team.</summary>
internal sealed class HeldAsk
{
    public required RoundAsk Ask { get; init; }

    public long TeamId { get; init; }
}
