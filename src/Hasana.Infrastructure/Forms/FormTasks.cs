using Hasana.Application.Forms;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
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
    IActivityLog activity,
    ITaskHands hands,
    IMentionFollowing following,
    IMentionRelating relating,
    INoticeProducer notices,
    IMarkdownText markdownText,
    TimeProvider clock) : IFormTasks
{
    public async Task<long> MakeAsync(Form form, FormFilling filling, CancellationToken cancellationToken)
    {
        TaskItem task = new()
        {
            ProjectId = form.ProjectId,
            Name = filling.AnswerFor(FormAnswerPlace.Name)!.Line.ReplaceLineEndings(" ").Trim(),
            RequestedDate = filling.AnswerFor(FormAnswerPlace.RequestedDate)?.Date,
            CreatedAt = clock.GetUtcNow(),
        };
        task.Describe(TextLimit.OF_FORM_ANSWERS.Store(filling.ToDescription(), markdownText));
        int position = await db.SectionsOfProject(form.ProjectId).NextPlaceAsync(null, cancellationToken);
        task.Homes.Add(new TaskHome { ProjectId = form.ProjectId, Position = position });
        db.Tasks.Add(task);
        db.TaskForms.Add(new TaskForm { Task = task, FormId = form.Id });
        activity.Record(task, new ActivityChange(ActivityKind.CreatedThroughForm, To: form.Name, TargetId: form.Id));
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
            await notices.ProduceFormMentionsAsync(task, cancellationToken);
            await relating.RelateMentionedTasksAsync(taskId, mentions, cancellationToken);
        }, cancellationToken);
    }
}
