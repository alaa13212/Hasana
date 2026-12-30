using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Comments;

internal sealed class QuestionAnswers(INoticeProducer notices) : IQuestionAnswers
{
    public async Task TakeAsync(TaskItem task, Comment answer, CancellationToken cancellationToken)
    {
        await notices.ProduceAnswerAsync(task, answer, cancellationToken);
        task.QuestionAsker = default;
    }
}
