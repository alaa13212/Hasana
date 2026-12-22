using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Comments;

/// <summary>Takes Requesters' comments as answers to the questions asked of them, within the open change.</summary>
internal interface IQuestionAnswers
{
    /// <summary>
    ///     Ends the open question of <paramref name="task" /> with <paramref name="answer" />, a saved comment of its Requester: tells the assignee and whoever
    ///     asked, and brings the task back to its assignee.
    /// </summary>
    Task TakeAsync(TaskItem task, Comment answer, CancellationToken cancellationToken);
}
