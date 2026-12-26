using Hasana.Application.Attachments;
using Hasana.Application.Extensions;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Attachments;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Goals;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.ProjectTemplates;
using Hasana.Infrastructure.TaskTemplates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Attachments;

internal sealed class TextPictures(
    HasanaDbContext db,
    IWorkChanges changes,
    IGoalAccess goals,
    IProjectAccess projects,
    IProjectTemplateAccess projectTemplates,
    ITaskTemplateAccess taskTemplates,
    ICurrentSession session,
    TimeProvider clock) : ITextPictures
{
    public async Task RequirePlaceAsync(AttachmentPlace place, CancellationToken cancellationToken)
    {
        if (place.TaskId != 0 || new[] { place.GoalId, place.FormId, place.ProjectTemplateId, place.TaskTemplateId }.Count(id => id is not null) != 1
                              || (place.ProjectId ?? place.RecordedDecisionId ?? place.PrivateNoteId ?? place.DeliverableId ?? place.DecisionRequestId) is not null || place.IsForComment)
            throw new RefusedException(Refusal.UnknownAttachment);

        if (place.GoalId is { } goalId)
            await goals.RequireChangeAsync(goalId, cancellationToken);
        else if (place.TaskTemplateId is { } taskTemplateId)
            await taskTemplates.RequireChangeAsync(taskTemplateId, cancellationToken);
        else if (place.FormId is { } formId)
            await RequireFormChangeAsync(formId, cancellationToken);
        else
            await RequireProjectTemplateChangeAsync(place.ProjectTemplateId!.Value, cancellationToken);
    }

    public async Task FollowAsync(TextOwner owner, CancellationToken cancellationToken)
    {
        await changes.SaveSoFarAsync(cancellationToken);
        long[] ids = await db.Attachments.Where(owner.HasPicture).Select(picture => picture.Id).ToArrayAsync(cancellationToken);
        if (ids.Length == 0)
            return;

        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM attachments WHERE id = ANY({ids}) ORDER BY id FOR UPDATE", cancellationToken);
        HashSet<long> shown = (await ReadTextsAsync(owner, cancellationToken)).SelectMany(text => text.ParseMarkdown(cancellationToken).AttachmentIds()).ToHashSet();
        DateTimeOffset now = clock.GetUtcNow();
        foreach (Attachment picture in await db.Attachments.Where(picture => ids.Contains(picture.Id)).ToListAsync(cancellationToken))
            picture.LeftTextAt = shown.Contains(picture.Id) ? null : picture.LeftTextAt ?? now;
    }

    public async Task<string> CopyAsync(TextCopy copy, CancellationToken cancellationToken)
    {
        long[] ids = copy.Text.ParseMarkdown(cancellationToken).AttachmentIds();
        if (ids.Length == 0)
            return copy.Text;

        Dictionary<long, Attachment> copies = new();
        foreach (Attachment picture in await db.Attachments.AsNoTracking().Where(copy.From.HasPicture).Where(picture => ids.Contains(picture.Id) && picture.Scan == ScanState.Ready).ToListAsync(cancellationToken))
        {
            Attachment made = copies[picture.Id] = picture.Copy();
            (made.AddedById, made.AddedAt) = (session.RequirePersonId(), clock.GetUtcNow());
            copy.To.Take(made);
        }

        db.Attachments.AddRange(copies.Values);
        await changes.SaveSoFarAsync(cancellationToken);
        return copy.Text.ReplaceAttachments(ids.ToDictionary(id => id, id => copies.GetValueOrDefault(id)?.Id), cancellationToken);
    }

    private async Task RequireFormChangeAsync(long formId, CancellationToken cancellationToken)
    {
        long projectId = await db.Forms.Where(form => form.Id == formId).Select(form => (long?)form.ProjectId).SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownForm);
        Task<Project> read = projects.RequireReadAsync(projectId, cancellationToken);
        await read.RefuseUnknownProjectAsAsync(Refusal.UnknownForm);
        if (session.IsAgent || !await projects.CanDispatchAsync((await read).TeamId, cancellationToken))
            throw new RefusedException(Refusal.FormChangeNotAllowed);
    }

    private async Task RequireProjectTemplateChangeAsync(long templateId, CancellationToken cancellationToken)
    {
        ProjectTemplate template = await projectTemplates.RequireReadAsync(db.ProjectTemplates.AsNoTracking(), templateId, cancellationToken);
        if (!await projects.CanWorkAsync(template.TeamId, cancellationToken))
            throw new RefusedException(Refusal.ProjectTemplateChangeNotAllowed);
    }

    /// <summary>Every text of <paramref name="owner" /> that shows its pictures.</summary>
    private async Task<IReadOnlyList<string>> ReadTextsAsync(TextOwner owner, CancellationToken cancellationToken)
    {
        if (owner.ProjectTemplateId is not { } templateId)
        {
            IQueryable<string> texts = owner switch
            {
                { GoalId: { } goalId } => db.Goals.Where(goal => goal.Id == goalId).Select(goal => goal.Description),
                { FormId: { } formId } => db.Forms.Where(form => form.Id == formId).Select(form => form.Introduction),
                { ProjectId: { } projectId } => db.Projects.Where(project => project.Id == projectId).Select(project => project.Description),
                { TaskTemplateId: { } taskTemplateId } => db.TaskTemplateTasks.Where(task => task.TaskTemplateId == taskTemplateId).Select(task => task.Description),
                _ => throw new ArgumentOutOfRangeException(nameof(owner), owner, null),
            };
            return await texts.ToListAsync(cancellationToken);
        }

        List<ProjectTemplatePart> forms = await db.ProjectTemplateParts.AsNoTracking().Where(part => part.ProjectTemplateId == templateId && part.Kind == ProjectTemplatePartKind.Form).ToListAsync(cancellationToken);
        string description = await db.ProjectTemplates.Where(template => template.Id == templateId).Select(template => template.Description).SingleAsync(cancellationToken);
        return [description, .. forms.Select(part => part.Read<FormContentForm>().Introduction)];
    }
}
