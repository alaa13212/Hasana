using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Gives a task values of Custom fields, with its history, within the open change.</summary>
internal interface ITaskFieldAnswers
{
    /// <summary>Gives <paramref name="task" /> each of <paramref name="answers" />, an empty one clearing its field, which is read with its options and which the caller has checked the task has.</summary>
    Task SetAsync(TaskItem task, IReadOnlyDictionary<CustomField, FieldAnswer> answers, CancellationToken cancellationToken);
}
