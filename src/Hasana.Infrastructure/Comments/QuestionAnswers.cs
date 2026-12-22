using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.MyWork;

namespace Hasana.Infrastructure.Comments;

internal sealed class QuestionAnswers(INoticeProducer notices, IMyTaskPlaces places) : IQuestionAnswers
{
    public async Task TakeAsync(TaskItem task, Comment answer, CancellationToken cancellationToken)
    {
        await notices.ProduceAnswerAsync(task, answer, cancellationToken);
        task.QuestionAskedById = null;
        if (!task.IsWithReviewers)
            await places.BringBackAsync(task, cancellationToken);
    }
}
