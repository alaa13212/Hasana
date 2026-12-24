using Hasana.Application.Forms;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Forms;

internal sealed class FormTasks(
    HasanaDbContext db,
    IWorkChanges changes,
    INewTasks newTasks,
    ITaskHands hands,
    IMentionFollowing following,
    IMentionRelating relating,
    INoticeProducer notices,
    IMarkdownText markdownText) : IFormTasks
{
    public async Task<long> MakeAsync(Form form, FormFilling filling, CancellationToken cancellationToken)
    {
        string name = filling.AnswerFor(FormAnswerPlace.Name)!.Line.ReplaceLineEndings(" ").Trim();
        ActivityChange made = new(ActivityKind.CreatedThroughForm, To: form.Name, TargetId: form.Id);
        TaskItem task = await newTasks.AddAsync(new NewTask(form.ProjectId, name, made), cancellationToken);
        task.RequestedDate = filling.AnswerFor(FormAnswerPlace.RequestedDate)?.Date;
        task.Describe(TextLimit.OF_FORM_ANSWERS.Store(filling.ToDescription(), markdownText));
        db.FormMadeTasks.Add(new FormMadeTask { Task = task, FormId = form.Id });
        await changes.SaveSoFarAsync(cancellationToken);
        await hands.LandAsync(task, form.Project.TeamId, cancellationToken);
        return task.Id;
    }

    public async Task SettleMentionsAsync(long taskId, CancellationToken cancellationToken)
    {
        string description = await db.Tasks.Where(task => task.Id == taskId).Select(task => task.Description).SingleAsync(cancellationToken);
        IReadOnlyList<MentionLink> mentions = description.Mentions();
        if (mentions.Count == 0)
            return;

        await changes.ChangeTasksAsync([taskId, .. mentions.IdsOf(MentionKind.Task)], async () =>
        {
            TaskItem task = await db.Tasks.SingleAsync(item => item.Id == taskId, cancellationToken);
            await following.FollowMentionedPeopleAsync(taskId, mentions, cancellationToken);
            await notices.ProduceDescriptionMentionsAsync(task, string.Empty, cancellationToken);
            await relating.RelateMentionedTasksAsync(taskId, mentions, cancellationToken);
        }, cancellationToken);
    }
}
