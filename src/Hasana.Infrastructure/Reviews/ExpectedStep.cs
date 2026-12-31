using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>A change to where the Expected deliverables of a task stand: the progress before and after it.</summary>
internal readonly record struct ExpectedStep(TaskItem Task, ExpectedProgress Before, ExpectedProgress After)
{
    /// <summary>What arrived with it; null when nothing did.</summary>
    public ExpectedArrival? Arrival { get; init; }

    /// <summary>Whether it left nothing missing where something was before.</summary>
    public bool HasStoppedMissing => !Before.HasNothingMissing && After.HasNothingMissing;
}
