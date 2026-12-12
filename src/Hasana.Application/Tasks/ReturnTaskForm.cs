using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What returning a task to its team's Intake asks: the task and why.</summary>
public sealed class ReturnTaskForm
{
    public const int MAX_NOTE_LENGTH = 500;

    public long TaskId { get; set; }

    [NotBlank(Refusal.MissingNote)]
    [MaxTextLength(Refusal.NoteTooLong, MAX_NOTE_LENGTH)]
    public string Note { get; set; } = string.Empty;
}
