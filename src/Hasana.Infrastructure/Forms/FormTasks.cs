using Hasana.Application.Extensions;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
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
    INoticeProducer notices,
    IOutsideFiles outsideFiles,
    IMarkdownText markdownText,
    IChangeActor actor,
    TimeProvider clock) : IFormTasks
{
    public async Task<long> MakeAsync(Form form, FormContent content, CancellationToken cancellationToken)
    {
        FormFilling filling = content.Filling;
        FormOutcome outcome = new(await ReadSendingAsync(form, content, cancellationToken));
        ActivityChange made = new(ActivityKind.CreatedThroughForm, To: form.Name, TargetId: form.Id);
        TaskItem task = await newTasks.AddAsync(new NewTask(form.ProjectId, outcome.Name, made) { SectionId = outcome.SectionId, IsOutside = content.Contact is not null }, cancellationToken);
        task.RequestedDate = filling.AnswerFor(FormAnswerPlace.RequestedDate)?.Date;
        task.Describe(content.Description?.TextFor(outcome, cancellationToken) ?? TextLimit.OF_FORM_ANSWERS.Store(outcome.ToDescription(markdown => markdown.ParseMarkdown(cancellationToken)), markdownText, cancellationToken));
        foreach ((long fieldId, FieldAnswer answer) in outcome.Fields)
        {
            TaskFieldValue value = TaskFieldValue.From(fieldId, answer);
            value.Task = task;
            db.TaskFieldValues.Add(value);
        }

        db.TaskTags.AddRange(outcome.TagIds.Select(tagId => new TaskTag { Task = task, TagId = tagId }));
        db.FormMadeTasks.Add(new FormMadeTask { Task = task, FormId = form.Id });
        List<QuestionAnswer> withFiles = filling.Answers.Where(answer => answer.Question.Fills == FormAnswerPlace.Attachments && answer.IsGiven).ToList();
        IReadOnlyList<Attachment> uploads = await FindUploadsAsync(form.Id, withFiles, cancellationToken);
        List<Attachment> links = withFiles.SelectMany(answer => answer.Files).Where(file => !file.IsUpload).Select(LinkOf).ToList();
        db.Attachments.AddRange(links);
        foreach (Attachment file in uploads.Concat(links))
            (file.Task, file.FormId, file.IsDraft) = (task, null, false);

        await changes.SaveSoFarAsync(cancellationToken);
        await SendAsync(task, form, cancellationToken);
        foreach (Attachment infected in uploads.Where(file => file.Scan == ScanState.Infected))
            await notices.ProduceFileInfectedAsync(infected, cancellationToken);

        return task.Id;
    }

    /// <summary>Lands the saved <paramref name="task" /> in the Intake <paramref name="form" /> sends to, or leaves it with nobody and tells the team that owns the project.</summary>
    private async Task SendAsync(TaskItem task, Form form, CancellationToken cancellationToken)
    {
        if (!form.IsAssigningNobody)
        {
            await hands.GiveNewAsync([new PlacedTask(task, new AssignmentPlacement(form.IntakeTeamId ?? form.Project.TeamId))], cancellationToken);
            return;
        }

        if (actor.PersonId is { } senderId)
        {
            task.RequesterId = senderId;
            db.TaskFollowers.Add(new TaskFollower { TaskId = task.Id, PersonId = senderId });
        }

        await notices.ProduceFormTaskUnassignedAsync(task, form.Project.TeamId, cancellationToken);
    }

    /// <summary><paramref name="form" /> as the caller sends it, with what <paramref name="content" /> holds.</summary>
    private async Task<FormSending> ReadSendingAsync(Form form, FormContent content, CancellationToken cancellationToken)
    {
        string sender = content.Contact?.Name ?? await ReadSenderNameAsync(cancellationToken);
        List<long> tagIds = await db.ProjectTags.Where(listing => listing.ProjectId == form.ProjectId).Select(listing => listing.TagId).ToListAsync(cancellationToken);
        return new FormSending(form, content.Filling, sender, tagIds.ToHashSet()) { Contact = content.Contact };
    }

    private async Task<string> ReadSenderNameAsync(CancellationToken cancellationToken)
    {
        long senderId = actor.RequirePersonId();
        return await db.People.Where(person => person.Id == senderId).Select(person => person.Name).SingleAsync(cancellationToken);
    }

    /// <summary>
    ///     The files the sender uploaded for the Form with <paramref name="formId" /> and gave in <paramref name="answers" />, someone without an account by their seals; refuses with
    ///     <see cref="Refusal.AnswerFileGone" /> every answer with a file that is not one of those, or that was sent already, and with <see cref="Refusal.OutsideFilesNotTaken" /> files from outside
    ///     while the install takes none.
    /// </summary>
    private async Task<IReadOnlyList<Attachment>> FindUploadsAsync(long formId, IReadOnlyList<QuestionAnswer> answers, CancellationToken cancellationToken)
    {
        long? senderId = actor.PersonId;
        Dictionary<AnswerFile, long?> ids = answers.SelectMany(answer => answer.Files).Where(file => file.IsUpload).Distinct()
            .ToDictionary(file => file, file => senderId is null ? outsideFiles.FindIdOf(file.Seal) : file.AttachmentId);
        if (ids.Count == 0)
            return [];

        if (senderId is null && !outsideFiles.CanTake)
            throw RefusedFor(Refusal.OutsideFilesNotTaken, answers.Where(answer => answer.Files.Any(ids.ContainsKey)));

        List<long> wanted = ids.Values.OfType<long>().Distinct().ToList();
        List<Attachment> uploads = await db.Attachments.Where(upload => wanted.Contains(upload.Id) && upload.IsDraft && upload.FormId == formId && upload.AddedById == senderId).ToListAsync(cancellationToken);
        HashSet<long> found = uploads.Select(upload => upload.Id).ToHashSet();
        List<QuestionAnswer> refused = answers.Where(answer => answer.Files.Any(file => file.IsUpload && !(ids[file] is { } id && found.Contains(id)))).ToList();
        return refused.Count == 0 ? uploads : throw RefusedFor(Refusal.AnswerFileGone, refused);
    }

    private static AnswersRefusedException RefusedFor(Refusal reason, IEnumerable<QuestionAnswer> answers) =>
        new(answers.Select(answer => new AnswerRefusal(answer.Question.Id, answer.Question.Label, reason)).ToList());

    private Attachment LinkOf(AnswerFile file)
    {
        Attachment link = file.ToLinkForm().ToLink();
        link.AddedById = actor.PersonId;
        link.AddedAt = clock.GetUtcNow();
        return link;
    }
}
