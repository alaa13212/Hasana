using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What adding several tasks at once asks: their names, in the order the tasks take.</summary>
public abstract class TaskNamesFormBase
{
    /// <summary>The most tasks added at once.</summary>
    public const int MAX_TASKS = 100;

    [NotEmpty(Refusal.MissingTaskName)]
    [MaxCount(Refusal.TooManyTaskLines, MAX_TASKS)]
    [RequiredTexts(Refusal.InvalidTaskLine, TaskItem.MAX_NAME_LENGTH)]
    public List<string> Names { get; set; } = [];
}
