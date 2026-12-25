using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Appreciations;

/// <summary>What giving or changing an Appreciation asks: the task and what plays.</summary>
public sealed class AppreciationForm
{
    public long TaskId { get; set; }

    [DefinedValue(Refusal.UnknownCelebration)]
    public Celebration Celebration { get; set; }
}
