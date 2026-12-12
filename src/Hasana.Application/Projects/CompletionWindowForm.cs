using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Projects;

/// <summary>What a custom completion window asks: how many days back count as recently completed.</summary>
public sealed class CompletionWindowForm
{
    [Chosen(Refusal.InvalidCompletionWindow)]
    [PositiveNumber(Refusal.InvalidCompletionWindow)]
    public int? Days { get; set; }
}
