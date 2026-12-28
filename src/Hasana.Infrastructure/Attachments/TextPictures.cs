using System.Globalization;
using Hasana.Application.Attachments;
using Hasana.Application.Extensions;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Forms;
using Hasana.Infrastructure.Goals;
using Hasana.Infrastructure.ProjectTemplates;
using Hasana.Infrastructure.TaskTemplates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Attachments;

internal sealed class TextPictures(
    HasanaDbContext db,
    IWorkChanges changes,
    IGoalAccess goals,
    IFormAccess forms,
    IProjectTemplateAccess projectTemplates,
    ITaskTemplateAccess taskTemplates,
    IVisibility visibility,
    IMarkdownText markdownText,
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
            await forms.RequireChangeAsync(formId, cancellationToken);
        else
            await projectTemplates.RequireChangeAsync(db.ProjectTemplates.AsNoTracking(), place.ProjectTemplateId!.Value, cancellationToken);
    }

    public async Task FollowAsync(TextOwner owner, CancellationToken cancellationToken)
    {
        await changes.SaveSoFarAsync(cancellationToken);
        long[] ids = await db.Attachments.Where(owner.HasPicture).Select(picture => picture.Id).ToArrayAsync(cancellationToken);
        if (ids.Length == 0)
            return;

        await HoldAsync(ids, cancellationToken);
        HashSet<long> shown = (await ReadTextsAsync(owner, cancellationToken)).SelectMany(text => text.ParseMarkdown(cancellationToken).AttachmentIds()).ToHashSet();
        DateTimeOffset now = clock.GetUtcNow();
        foreach (Attachment picture in await db.Attachments.Where(picture => ids.Contains(picture.Id)).ToListAsync(cancellationToken))
            picture.LeftTextAt = shown.Contains(picture.Id) ? null : picture.LeftTextAt ?? now;
    }

    public async Task<IReadOnlyList<StoredText>> OwnAsync(TextOwner owner, IReadOnlyList<StoredText> texts, CancellationToken cancellationToken)
    {
        long[] shownIds = texts.SelectMany(text => text.Value.ParseMarkdown(cancellationToken).PictureIds()).Distinct().ToArray();
        IQueryable<Attachment> own = db.Attachments.Where(owner.Holds);
        long[] foreignIds = shownIds.Length == 0 ? [] : shownIds.Except(await own.Where(file => shownIds.Contains(file.Id)).Select(file => file.Id).ToListAsync(cancellationToken)).ToArray();
        if (foreignIds.Length == 0)
            return texts;

        await HoldAsync([.. foreignIds, .. await db.Attachments.Where(owner.HasPicture).Select(picture => picture.Id).ToListAsync(cancellationToken)], cancellationToken);
        List<Attachment> foreign = (await db.Attachments.IgnoreQueryFilters().AsNoTracking().Where(file => foreignIds.Contains(file.Id) && file.StorageKey != null).ToListAsync(cancellationToken))
            .Where(file => AttachmentMedia.Of(file.Name).IsPicture).ToList();
        string[] keys = foreign.Select(picture => picture.StorageKey!).Distinct().ToArray();
        Dictionary<string, Attachment> owned = (await own.AsNoTracking().Where(file => keys.Contains(file.StorageKey!)).OrderBy(file => file.Id).ToListAsync(cancellationToken))
            .DistinctBy(file => file.StorageKey).ToDictionary(file => file.StorageKey!);
        IQueryable<Attachment> readable = db.ReadableAttachments(await visibility.GetScopeAsync(cancellationToken));
        HashSet<long> readableIds = (await readable.Where(file => foreignIds.Contains(file.Id)).Select(file => file.Id).ToListAsync(cancellationToken)).ToHashSet();
        foreach (Attachment picture in foreign.Where(picture => readableIds.Contains(picture.Id) && !owned.ContainsKey(picture.StorageKey!)))
        {
            Attachment made = owned[picture.StorageKey!] = CopyFor(owner, picture);
            made.LeftTextAt = made.AddedAt;
        }

        long[] copiedIds = foreign.Where(picture => readableIds.Contains(picture.Id)).Select(picture => picture.Id).ToArray();
        DateTimeOffset now = clock.GetUtcNow();
        IQueryable<Attachment> firstShown = db.Attachments.IgnoreQueryFilters().Where(Attachment.IS_PICTURE_NEVER_SHOWN).Where(picture => copiedIds.Contains(picture.Id));
        await changes.UpdateInBulkAsync(new BulkUpdate<Attachment>(firstShown, setters => setters.SetProperty(picture => picture.LeftTextAt, now), []), cancellationToken);
        await changes.SaveSoFarAsync(cancellationToken);
        Dictionary<long, long?> replacements = foreign.Where(picture => owned.ContainsKey(picture.StorageKey!)).ToDictionary(picture => picture.Id, picture => (long?)owned[picture.StorageKey!].Id);
        return texts.Select(text => text.WithAttachments(replacements, markdownText, cancellationToken)).ToList();
    }

    public async Task<IReadOnlyList<string>> CopyAsync(IReadOnlyList<TextCopy> copies, CancellationToken cancellationToken)
    {
        List<(TextCopy Copy, long[] Ids)> read = copies.Select(copy => (copy, copy.Text.ParseMarkdown(cancellationToken).AttachmentIds())).ToList();
        long[] allIds = read.SelectMany(item => item.Ids).Distinct().ToArray();
        if (allIds.Length == 0)
            return copies.Select(copy => copy.Text).ToList();

        List<Attachment> pictures = await db.Attachments.AsNoTracking().Where(picture => allIds.Contains(picture.Id) && picture.IsTextPicture && picture.Scan == ScanState.Ready).ToListAsync(cancellationToken);
        Dictionary<(TextOwner To, long Id), Attachment> made = new();
        foreach ((TextCopy copy, long[] ids) in read)
        {
            foreach (Attachment picture in pictures.Where(picture => ids.Contains(picture.Id) && TextOwner.Of(picture) == copy.From && !made.ContainsKey((copy.To, picture.Id))))
                made[(copy.To, picture.Id)] = CopyFor(copy.To, picture);
        }

        await changes.SaveSoFarAsync(cancellationToken);
        return read.Select(item => item.Copy.Text.ReplaceAttachments(item.Ids.ToDictionary(id => id, id => made.GetValueOrDefault((item.Copy.To, id))?.Id), cancellationToken)).ToList();
    }

    public async Task<ShownPictures> HoldAndFindShownAsync(long[] pictureIds, CancellationToken cancellationToken)
    {
        if (pictureIds.Length == 0)
            return new ShownPictures([], []);

        await HoldAsync(pictureIds, cancellationToken);
        List<string> ids = pictureIds.Select(id => id.ToInvariantString()).ToList();
        List<ShownPicture> shown = await db.Database.SqlQuery<ShownPicture>($"""
            SELECT DISTINCT found[1] AS id, is_draft
            FROM (
                SELECT description AS body, false AS is_draft FROM tasks
                UNION ALL SELECT body, false FROM comments
                UNION ALL SELECT text, true FROM drafts
                UNION ALL SELECT next_steps, true FROM drafts
                UNION ALL SELECT description, false FROM private_notes
                UNION ALL SELECT description, false FROM goals
                UNION ALL SELECT current_progress, false FROM goal_status_updates
                UNION ALL SELECT next_steps, false FROM goal_status_updates
                UNION ALL SELECT description, false FROM projects
                UNION ALL SELECT current_progress, false FROM status_updates
                UNION ALL SELECT next_steps, false FROM status_updates
                UNION ALL SELECT body, false FROM status_update_comments
                UNION ALL SELECT why, false FROM recorded_decisions
                UNION ALL SELECT context, false FROM decision_rounds
                UNION ALL SELECT answer, false FROM decision_rounds
                UNION ALL SELECT comment, false FROM review_verdicts
                UNION ALL SELECT comment, false FROM rule_actions
                UNION ALL SELECT introduction, false FROM forms
                UNION ALL SELECT description, false FROM project_templates
                UNION ALL SELECT content::text, false FROM project_template_parts
                UNION ALL SELECT description, false FROM task_template_tasks
            ) texts, regexp_matches(body, 'hasana:attachment/(\d+)', 'g') found
            WHERE body LIKE '%hasana:attachment/%' AND found[1] = ANY({ids})
            """).ToListAsync(cancellationToken);
        ILookup<bool, long> idsByDraft = shown.ToLookup(picture => picture.IsDraft, picture => long.Parse(picture.Id, CultureInfo.InvariantCulture));
        return new ShownPictures([.. idsByDraft[false]], [.. idsByDraft[true]]);
    }

    /// <summary>A copy of <paramref name="picture" />, added to <paramref name="owner" /> by the caller now.</summary>
    private Attachment CopyFor(TextOwner owner, Attachment picture)
    {
        Attachment made = picture.Copy();
        (made.AddedById, made.AddedAt) = (session.RequirePersonId(), clock.GetUtcNow());
        owner.Take(made);
        db.Attachments.Add(made);
        return made;
    }

    /// <summary>Holds the rows of the attachments with <paramref name="ids" /> until the open change ends.</summary>
    private Task HoldAsync(long[] ids, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM attachments WHERE id = ANY({ids}) ORDER BY id FOR UPDATE", cancellationToken);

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

        List<ProjectTemplatePart> formParts = await db.ProjectTemplateParts.AsNoTracking().Where(part => part.ProjectTemplateId == templateId && part.Kind == ProjectTemplatePartKind.Form).ToListAsync(cancellationToken);
        string description = await db.ProjectTemplates.Where(template => template.Id == templateId).Select(template => template.Description).SingleAsync(cancellationToken);
        return [description, .. formParts.Select(part => part.Read<FormContentForm>().Introduction)];
    }

    /// <summary>A picture found in a text.</summary>
    private sealed record ShownPicture(string Id, bool IsDraft);
}
