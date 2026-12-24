using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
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
    IMarkdownText markdownText,
    IChangeActor actor,
    TimeProvider clock) : IFormTasks
{
    public async Task<long> MakeAsync(Form form, FormFilling filling, CancellationToken cancellationToken)
    {
        string name = filling.AnswerFor(FormAnswerPlace.Name)!.Line.ReplaceLineEndings(" ").Trim();
        ActivityChange made = new(ActivityKind.CreatedThroughForm, To: form.Name, TargetId: form.Id);
        TaskItem task = await newTasks.AddAsync(new NewTask(form.ProjectId, name, made), cancellationToken);
        task.RequestedDate = filling.AnswerFor(FormAnswerPlace.RequestedDate)?.Date;
        task.Describe(TextLimit.OF_FORM_ANSWERS.Store(filling.ToDescription(), markdownText));
        db.FormMadeTasks.Add(new FormMadeTask { Task = task, FormId = form.Id });
        List<QuestionAnswer> withFiles = filling.Answers.Where(answer => answer.Question.Fills == FormAnswerPlace.Attachments && answer.IsGiven).ToList();
        IReadOnlyList<Attachment> uploads = await FindUploadsAsync(form.Id, withFiles, cancellationToken);
        List<Attachment> links = withFiles.SelectMany(answer => answer.Files).Where(file => file.AttachmentId is null).Select(LinkOf).ToList();
        db.Attachments.AddRange(links);
        foreach (Attachment file in uploads.Concat(links))
            (file.Task, file.FormId, file.IsDraft) = (task, null, false);

        await changes.SaveSoFarAsync(cancellationToken);
        await hands.LandAsync(task, form.Project.TeamId, cancellationToken);
        foreach (Attachment infected in uploads.Where(file => file.Scan == ScanState.Infected))
            await notices.ProduceFileInfectedAsync(infected, cancellationToken);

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

    /// <summary>
    ///     The files the sender uploaded for the Form with <paramref name="formId" /> and gave in <paramref name="answers" />; refuses with <see cref="Refusal.AnswerFileGone" />
    ///     every answer with a file that is not one of those, or that was sent already.
    /// </summary>
    private async Task<IReadOnlyList<Attachment>> FindUploadsAsync(long formId, IReadOnlyList<QuestionAnswer> answers, CancellationToken cancellationToken)
    {
        long senderId = actor.RequirePersonId();
        List<long> ids = answers.SelectMany(answer => answer.Files).Select(file => file.AttachmentId).OfType<long>().Distinct().ToList();
        List<Attachment> uploads = await db.Attachments.Where(upload => ids.Contains(upload.Id) && upload.IsDraft && upload.FormId == formId && upload.AddedById == senderId).ToListAsync(cancellationToken);
        HashSet<long> found = uploads.Select(upload => upload.Id).ToHashSet();
        List<AnswerRefusal> refused = answers.Where(answer => answer.Files.Any(file => file.AttachmentId is { } id && !found.Contains(id)))
            .Select(answer => new AnswerRefusal(answer.Question.Id, answer.Question.Label, Refusal.AnswerFileGone)).ToList();
        return refused.Count == 0 ? uploads : throw new AnswersRefusedException(refused);
    }

    private Attachment LinkOf(AnswerFile file)
    {
        Attachment link = file.ToLinkForm().ToLink();
        link.AddedById = actor.RequirePersonId();
        link.AddedAt = clock.GetUtcNow();
        return link;
    }
}
