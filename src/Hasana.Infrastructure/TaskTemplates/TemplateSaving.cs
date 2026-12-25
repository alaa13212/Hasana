using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TemplateSaving(HasanaDbContext db, ITemplateOffers offers, IMarkdownText markdownText, IJobQueue jobs, ICurrentSession session, TimeProvider clock) : ITemplateSaving
{
    public WrittenTemplate Read(TaskTemplateForm form, CancellationToken cancellationToken) =>
        new(form, form.Tasks.Select(task => TextLimit.OF_DESCRIPTION.Store(task.Description, markdownText, cancellationToken)).ToList());

    public async Task SaveAsync(TaskTemplate template, WrittenTemplate written, CancellationToken cancellationToken)
    {
        TaskTemplateForm form = written.Form;
        Dictionary<long, TaskTemplateTask> held = await db.TaskTemplateTasks.WithParts().Where(task => task.TaskTemplateId == template.Id).ToDictionaryAsync(task => task.Id, cancellationToken);
        if (form.Tasks.Any(task => task.Key > 0 && !held.ContainsKey(task.Key)))
            throw new RefusedException(Refusal.InvalidTemplateTasks);

        await RequireAssigneesAsync(form.Tasks.Select(task => task.Assignee).Except(held.Values.Select(TemplateAssignee.From)).ToList(), cancellationToken);
        long[] roleIds = template.ProjectTemplate?.Roles.Select(role => role.Id).ToArray() ?? [];
        if (form.Tasks.Any(task => task.Assignee.RoleId is { } roleId && !roleIds.Contains(roleId)))
            throw new RefusedException(Refusal.UnknownTemplateRole);

        TemplateOffer offer = await offers.ReadAsync(IdsOf(form.Tasks).And(TemplatePartIds.Of(held.Values)), template.ProjectTemplate, cancellationToken);
        Dictionary<long, Attachment> uploads = await FindUploadsAsync(form, cancellationToken);
        IReadOnlyList<IReadOnlySet<long>> projects = TaskTemplate.ProjectsAlong(form.Tasks.Select(task => (task.Depth, task.ProjectIds.AsEnumerable())), template.HomeId);
        List<TaskTemplateTask> saved = form.Tasks.Select(task => held.GetValueOrDefault(task.Key) ?? new TaskTemplateTask { TaskTemplate = template }).ToList();
        PositionedList.Number(saved);
        db.TaskTemplateTasks.AddRange(saved.Where(task => task.Id == 0));
        for (int index = 0; index < saved.Count; index++)
        {
            TaskSave save = new(form.Tasks[index], saved[index], offer, projects[index]) { Description = written.Descriptions[index] };
            Describe(save);
            SaveProjects(save);
            SaveFields(save);
            SaveTags(save);
            SaveFollowers(save);
            await SaveFilesAsync(save, uploads, cancellationToken);
        }

        SaveDependencies(form.Tasks, saved);
        List<TaskTemplateTask> removed = held.Values.Except(saved).ToList();
        await ReleaseAsync(removed.SelectMany(task => task.Attachments), cancellationToken);
        db.TaskTemplateTasks.RemoveRange(removed);
    }

    public async Task ReleaseFilesAsync(IReadOnlyCollection<long> templateIds, CancellationToken cancellationToken) =>
        await ReleaseAsync(await db.Attachments.AsNoTracking().Where(file => templateIds.Contains(file.TaskTemplateId ?? 0)).ToListAsync(cancellationToken), cancellationToken);

    private static TemplatePartIds IdsOf(IReadOnlyCollection<TemplateTaskForm> tasks) => new(
        tasks.SelectMany(task => task.ProjectIds).ToHashSet(),
        tasks.SelectMany(task => task.Fields).Select(field => field.FieldId).ToHashSet(),
        tasks.SelectMany(task => task.TagIds).ToHashSet(),
        tasks.SelectMany(task => task.FollowerIds).ToHashSet());

    private static void SaveProjects(TaskSave save)
    {
        (TemplateTaskForm wanted, TaskTemplateTask task, TemplateOffer offer, _) = save;
        task.Projects.RemoveAll(listing => offer.IsReadable(listing.ProjectId) && !wanted.ProjectIds.Contains(listing.ProjectId));
        foreach (long projectId in wanted.ProjectIds.Except(task.Projects.Select(listing => listing.ProjectId)).Where(id => id != task.TaskTemplate.HomeId).ToList())
        {
            if (!offer.CanAddTo(projectId))
                throw new RefusedException(offer.IsReadable(projectId) ? Refusal.ProjectChangeNotAllowed : Refusal.UnknownProject);

            task.Projects.Add(new TemplateTaskProject { ProjectId = projectId });
        }
    }

    private static void SaveFields(TaskSave save)
    {
        (TemplateTaskForm wanted, TaskTemplateTask task, TemplateOffer offer, IReadOnlySet<long> projectIds) = save;
        Dictionary<long, FieldAnswer> answers = new();
        foreach (TemplateFieldForm form in wanted.Fields)
        {
            if (!offer.IsFieldReadable(form.FieldId))
                throw new RefusedException(Refusal.UnknownField);

            answers[form.FieldId] = offer.Fields[form.FieldId].Accept(form);
        }

        task.Fields.RemoveAll(value => offer.IsFieldReadable(value.CustomFieldId) && answers.GetValueOrDefault(value.CustomFieldId).IsEmpty);
        task.OwnFields.RemoveAll(value => answers.GetValueOrDefault(value.FieldId).IsEmpty);
        IReadOnlyList<TemplateTaskField> held = task.FieldValues();
        foreach ((long fieldId, FieldAnswer answer) in answers.Where(entry => !entry.Value.IsEmpty))
        {
            if (held.SingleOrDefault(field => field.CustomFieldId == fieldId) is { } value && new FieldAnswer(value.Text, value.Number, value.OptionId) == answer)
                continue;

            if (!offer.IsFieldListed(fieldId, projectIds))
                throw new RefusedException(Refusal.FieldNotOnTask);

            task.Give(offer.Fields[fieldId], answer);
        }
    }

    private static void SaveTags(TaskSave save)
    {
        (TemplateTaskForm wanted, TaskTemplateTask task, TemplateOffer offer, IReadOnlySet<long> projectIds) = save;
        task.Tags.RemoveAll(tag => offer.IsTagReadable(tag.TagId) && !wanted.TagIds.Contains(tag.TagId));
        List<long> added = wanted.TagIds.Except(task.Tags.Select(tag => tag.TagId)).ToList();
        if (added.Any(tagId => !offer.IsTagListed(tagId, projectIds)))
            throw new RefusedException(Refusal.UnknownTag);

        task.Tags.AddRange(added.Select(tagId => new TemplateTaskTag { TagId = tagId }));
    }

    private static void SaveFollowers(TaskSave save)
    {
        (TemplateTaskForm wanted, TaskTemplateTask task, TemplateOffer offer, _) = save;
        task.Followers.RemoveAll(follower => !wanted.FollowerIds.Contains(follower.PersonId));
        List<long> added = wanted.FollowerIds.Except(task.Followers.Select(follower => follower.PersonId)).ToList();
        if (added.Any(personId => !offer.ActivePersonIds.Contains(personId)))
            throw new RefusedException(Refusal.UnknownPerson);

        task.Followers.AddRange(added.Select(personId => new TemplateTaskFollower { PersonId = personId }));
    }

    private static void SaveDependencies(IReadOnlyList<TemplateTaskForm> wanted, IReadOnlyList<TaskTemplateTask> saved)
    {
        Dictionary<long, TaskTemplateTask> byKey = wanted.Zip(saved).Where(pair => pair.First.Key != 0).ToDictionary(pair => pair.First.Key, pair => pair.Second);
        foreach ((TemplateTaskForm form, TaskTemplateTask task) in wanted.Zip(saved))
        {
            Dictionary<TaskTemplateTask, DependencyType> links = form.BlockedBy.ToDictionary(link => byKey[link.BlockingKey], link => link.Type);
            task.BlockedBy.RemoveAll(link => links.Keys.All(blocking => blocking != link.BlockingTask));
            foreach ((TaskTemplateTask blocking, DependencyType type) in links)
            {
                if (task.BlockedBy.SingleOrDefault(item => item.BlockingTask == blocking) is { } link)
                    link.Type = type;
                else
                    task.BlockedBy.Add(new TemplateDependency { BlockingTask = blocking, Type = type });
            }
        }
    }

    /// <summary>Refuses with <paramref name="reason" /> when there are <paramref name="refused" /> assignees, naming them.</summary>
    private static void RequireNone(Refusal reason, IEnumerable<TemplateAssignee> refused)
    {
        List<TemplateAssignee> named = refused.Distinct().ToList();
        if (named.Count > 0)
            throw new TemplateAssigneesRefusedException(new TemplateAssigneesRefusal(reason, named));
    }

    private static void Describe(TaskSave save)
    {
        (TemplateTaskForm wanted, TaskTemplateTask task, _, _) = save;
        if (wanted.IsMilestone && !task.IsMilestone && task.TaskTemplate.HomeKind != ProjectKind.Delivery)
            throw new RefusedException(Refusal.MilestoneNeedsDeliveryProject);

        task.Depth = wanted.Depth;
        task.Name = wanted.Name.Trim();
        if (task.Id == 0)
            task.Describe(save.Description);

        task.StartAfter = wanted.StartAfter;
        task.DueAfter = wanted.DueAfter;
        task.GiveTo(wanted.Assignee.After(TemplateAssignee.From(task)));
        task.IsMilestone = wanted.IsMilestone;
        task.Repeat = TemplateRepeat.Of(wanted.Repeat.Pattern);
    }

    /// <summary>The files the caller uploaded for the template of <paramref name="form" /> and names in it, by id.</summary>
    private async Task<Dictionary<long, Attachment>> FindUploadsAsync(TaskTemplateForm form, CancellationToken cancellationToken)
    {
        long callerId = session.RequirePersonId();
        List<long> ids = form.Tasks.SelectMany(task => task.Files).Select(file => file.AttachmentId).OfType<long>().ToList();
        return await db.Attachments.Where(file => ids.Contains(file.Id) && file.IsDraft && file.TaskTemplateId == form.TemplateId && file.AddedById == callerId)
            .ToDictionaryAsync(file => file.Id, cancellationToken);
    }

    /// <summary>Keeps, adds and takes off files and links as wanted, moving each of <paramref name="uploads" /> it adds onto the task.</summary>
    private async Task SaveFilesAsync(TaskSave save, Dictionary<long, Attachment> uploads, CancellationToken cancellationToken)
    {
        (TemplateTaskForm wanted, TaskTemplateTask task, _, _) = save;
        HashSet<long> keptIds = wanted.Files.Select(file => file.AttachmentId).OfType<long>().ToHashSet();
        List<Attachment> removed = task.Attachments.Where(file => !keptIds.Contains(file.Id)).ToList();
        await ReleaseAsync(removed, cancellationToken);
        db.Attachments.RemoveRange(removed);
        foreach (long id in keptIds.Except(task.Attachments.Select(file => file.Id)).ToList())
        {
            if (!uploads.Remove(id, out Attachment? upload))
                throw new RefusedException(Refusal.UnknownAttachment);

            (upload.TaskTemplateTask, upload.IsDraft) = (task, false);
        }

        foreach (TemplateFile file in wanted.Files.Where(file => file.AttachmentId is null))
        {
            Attachment link = file.ToLinkForm().ToLink();
            (link.TaskTemplate, link.TaskTemplateTask) = (task.TaskTemplate, task);
            (link.AddedById, link.AddedAt) = (session.RequirePersonId(), clock.GetUtcNow());
            db.Attachments.Add(link);
        }
    }

    private async Task ReleaseAsync(IEnumerable<Attachment> files, CancellationToken cancellationToken)
    {
        foreach (string key in files.Select(file => file.StorageKey).OfType<string>().Distinct())
            await jobs.EnqueueAsync(new ReleaseAttachmentContent(key), cancellationToken);
    }

    /// <summary>Refuses with <see cref="Refusal.UnknownTeam" />, <see cref="Refusal.TeamRetired" /> or <see cref="Refusal.AssigneeNotInTeam" /> unless each of <paramref name="added" /> can be given tasks, naming those that cannot.</summary>
    private async Task RequireAssigneesAsync(IReadOnlyList<TemplateAssignee> added, CancellationToken cancellationToken)
    {
        long[] teamIds = added.Select(assignee => assignee.TeamId).OfType<long>().Distinct().ToArray();
        Dictionary<long, bool> known = await db.Teams.Where(team => teamIds.Contains(team.Id)).ToDictionaryAsync(team => team.Id, team => team.RetiredAt != null, cancellationToken);
        RequireNone(Refusal.UnknownTeam, added.Where(assignee => assignee.TeamId is { } teamId && !known.ContainsKey(teamId)));
        RequireNone(Refusal.TeamRetired, added.Where(assignee => assignee.TeamId is { } teamId && known[teamId]));
        List<TemplateAssignee> people = added.Where(assignee => assignee.Kind == TemplateAssigneeKind.Person).ToList();
        RequireNone(Refusal.AssigneeNotInTeam, people.Except(await offers.ReadAssignableAsync(people, cancellationToken)));
    }

    /// <summary>One task to save: what is wanted of it, the task, what the caller may use, and the ids of the projects it then lives in.</summary>
    private readonly record struct TaskSave(TemplateTaskForm Wanted, TaskTemplateTask Task, TemplateOffer Offer, IReadOnlySet<long> ProjectIds)
    {
        /// <summary>The description of the task as it is stored.</summary>
        public required StoredText Description { get; init; }
    }
}
