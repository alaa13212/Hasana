namespace Hasana.Application.Tasks;

/// <summary>What setting, changing or stopping a task's Repeat asks; no kind stops it.</summary>
public sealed class RepeatForm : RepeatPatternForm
{
    public long TaskId { get; set; }
}
