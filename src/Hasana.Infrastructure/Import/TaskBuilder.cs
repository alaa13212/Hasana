using System.Text.Json.Nodes;
using Hasana.Domain;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Builds the rows of crawled tasks, their subtasks, the reviews of their approvals and everything on them, adding nothing to the database.</summary>
internal sealed class TaskBuilder(BuildScope scope, IMarkdownText markdown)
{
    private const string SECTION_SUBTYPE = "section";

    private const string KEPT_BY_ASANA = "asana";

    private readonly List<IWorkRecord> _rows = new();

    private readonly ImportedReview _reviews = new(scope);

    private readonly ImportReport _report = new(scope.Source);

    /// <summary>The rows built so far, each task with its comments, likes, attachments and the rest as a row of its own.</summary>
    public IReadOnlyList<IWorkRecord> Rows => _rows;

    /// <summary>What did not arrive as Asana held it among what was built so far.</summary>
    public IReadOnlyList<ImportReportEntry> Report => _report.Entries;

    /// <summary>Builds a task listed in the project, in the section Asana puts it in, and its subtasks.</summary>
    public void AddListed(TaskNode node)
    {
        TaskItem task = AddTask(node, null);
        long? sectionId = SectionOf(node.Task);
        task.Homes.Add(new TaskHome { ProjectId = scope.ProjectId, SectionId = sectionId, Position = scope.NextHomePosition(sectionId) });
        AddSubtasks(task, node);
    }

    /// <summary>Lists the task already in Hasana, with the id <paramref name="taskId" />, in the project too, in the section Asana puts it in, with its values of the project's own custom fields.</summary>
    public void AddHomeOf(long taskId, TaskNode node)
    {
        long? sectionId = SectionOf(node.Task);
        _rows.Add(new TaskHome { TaskId = taskId, ProjectId = scope.ProjectId, SectionId = sectionId, Position = scope.NextHomePosition(sectionId) });
        foreach (TaskFieldValue value in FieldValuesOf(node.Task))
        {
            value.TaskId = taskId;
            _rows.Add(value);
        }
    }

    /// <summary>The id of the section of the project that Asana puts the task in; null for none.</summary>
    private long? SectionOf(JsonObject task)
    {
        string? sectionGid = task["memberships"].RecordsOf().FirstOrDefault(membership => membership["project"].GidOf() == scope.Source.Gid)?["section"].GidOf();
        return sectionGid is not null && scope.SectionIds.TryGetValue(sectionGid, out long id) ? id : null;
    }

    private TaskItem AddTask(TaskNode node, TaskItem? parent)
    {
        JsonObject json = node.Task;
        DateTimeOffset created = json["created_at"].AsMoment() ?? scope.Now;
        bool isCompleted = json["completed"].AsFlag() ?? false;
        TaskItem task = new()
        {
            ProjectId = scope.ProjectId,
            Parent = parent,
            Name = json["name"].AsName(TaskItem.MAX_NAME_LENGTH) is { Length: > 0 } name ? name : node.Gid,
            Status = isCompleted ? WorkStatus.Done : WorkStatus.ToDo,
            CreatedAt = created,
            ClosedAt = isCompleted ? json["completed_at"].AsMoment() ?? created : null,
            DueDate = DueDayOf(json),
            ImportLoadId = scope.Source.LoadId,
            AsanaGid = node.Gid,
        };
        task.OriginalDueDate = task.DueDate;
        if (node.IsMilestone)
            ArriveAsMilestone(task);

        if (StartDayOf(json) is { } start && task.SetStartDate(start) != StartDateFault.None)
            _report.Add(new ReportedLoss(ImportReportKind.TaskStartDateDropped, task.Name, start));

        task.Describe(StoredText.Of(AsanaText.ToMarkdown(json["notes"].AsText(), TaskItem.MAX_DESCRIPTION_LENGTH), markdown));
        if (parent is not null)
            task.Ancestors = parent.Ancestors.Select(above => new TaskAncestor { Ancestor = above.Ancestor }).Append(new TaskAncestor { Ancestor = parent }).ToList();

        if (PersonOf(json["assignee"].GidOf()) is { } assigneeId)
            task.Place(new AssignmentPlacement(scope.TeamId, assigneeId), created);

        _rows.Add(task);
        _rows.Add(new TaskActivity { Task = task, ActorId = scope.StarterId, At = scope.Now, Kind = ActivityKind.ImportedFromAsana });
        AddFollowers(task, json);
        AddTags(task, node);
        AddLikes(task, json);
        AddFieldValues(task, json);
        AddComments(new CommentBatch(task, node.Comments, null));
        AddAttachments(task, node);
        return task;
    }

    /// <summary>Marks <paramref name="task" /> a Milestone in a Delivery project, telling nobody of a date already passed; a Backlog keeps it an ordinary task, which the report lists once.</summary>
    private void ArriveAsMilestone(TaskItem task)
    {
        if (scope.ProjectKind == ProjectKind.Backlog)
        {
            if (scope.ReportedMilestones.Add(task.AsanaGid!))
                _report.Add(new ReportedLoss(ImportReportKind.MilestoneMadeTask, task.Name, task.DueDate) { Gid = task.AsanaGid });

            return;
        }

        task.MarkMilestone();
        task.CountPassedMilestoneDateAsTold(scope.Calendar.Today);
    }

    private void AddSubtasks(TaskItem parent, TaskNode node)
    {
        SubtaskSection? section = null;
        int sectionPosition = 0;
        int position = 0;
        List<TaskNode> approvals = new();
        foreach (TaskNode child in node.Children)
        {
            if (_reviews.IsMatched(child))
            {
                approvals.Add(child);
                AddApprovalComments(parent, child);
                AddAttachments(parent, child);
                continue;
            }

            if (child.Task["resource_subtype"].AsText() == SECTION_SUBTYPE)
            {
                section = new SubtaskSection { Task = parent, Name = child.Task["name"].AsName(DisplayName.MAX_LENGTH), Position = ++sectionPosition };
                _rows.Add(section);
                position = 0;
                continue;
            }

            TaskItem subtask = AddTask(child, parent);
            subtask.Section = section;
            subtask.Position = ++position;
            AddSubtasks(subtask, child);
        }

        if (approvals.Count > 0)
            _rows.AddRange(_reviews.Build(parent, approvals));
    }

    private void AddFollowers(TaskItem task, JsonObject json)
    {
        foreach (long personId in IdsOf(json["followers"].RecordsOf().Select(follower => follower.GidOf()), scope.People))
            task.Followers.Add(new TaskFollower { PersonId = personId });
    }

    private void AddTags(TaskItem task, TaskNode node)
    {
        foreach (long tagId in IdsOf(node.Tags.Select(tag => tag.GidOf()), scope.Tags))
            _rows.Add(new TaskTag { Task = task, TagId = tagId });
    }

    private void AddLikes(TaskItem task, JsonObject json)
    {
        foreach (long personId in IdsOf(json["likes"].RecordsOf().Select(like => like["user"].GidOf()), scope.People))
            _rows.Add(new TaskLike { Task = task, PersonId = personId });
    }

    private void AddFieldValues(TaskItem task, JsonObject json)
    {
        foreach (TaskFieldValue value in FieldValuesOf(json))
        {
            value.Task = task;
            _rows.Add(value);
        }
    }

    private IEnumerable<TaskFieldValue> FieldValuesOf(JsonObject json)
    {
        foreach (JsonObject value in json["custom_fields"].RecordsOf())
        {
            if (value.GidOf() is { } gid && scope.Fields.TryGetValue(gid, out FieldMap? field) && ValueOf(value, field) is { } row)
                yield return row;
        }
    }

    private static TaskFieldValue? ValueOf(JsonObject value, FieldMap field)
    {
        TaskFieldValue row = new() { CustomFieldId = field.Id };
        switch (field.Kind)
        {
            case CustomFieldKind.Number:
                row.Number = value["number_value"].AsNumber();
                return row.Number is null ? null : row;
            case CustomFieldKind.Dropdown:
                row.OptionId = OptionOf(value["enum_value"] as JsonObject, field);
                return row.OptionId is null ? null : row;
            default:
                string text = (value["text_value"].AsText() ?? value["display_value"].AsText() ?? string.Empty).Trim();
                row.Text = text.CutTo(CustomField.MAX_TEXT_LENGTH);
                return row.Text.Length == 0 ? null : row;
        }
    }

    private static long? OptionOf(JsonObject? chosen, FieldMap field)
    {
        if (chosen is null)
            return null;

        if (chosen.GidOf() is { } gid && field.OptionsByGid.TryGetValue(gid, out long byGid))
            return byGid;

        return chosen["name"].AsText() is { } name && field.OptionsByName.TryGetValue(name.Trim().ToLowerInvariant(), out long byName) ? byName : null;
    }

    /// <summary>The comments of an approval that its review does not use, on the approval's parent task.</summary>
    private void AddApprovalComments(TaskItem parent, TaskNode approval)
    {
        JsonObject? used = ImportedReview.UsedStory(approval);
        AddComments(new CommentBatch(parent, approval.Comments.Where(story => !ReferenceEquals(story, used)), ImportedReview.NameOf(approval)));
    }

    private void AddComments(CommentBatch batch)
    {
        (TaskItem task, IEnumerable<JsonObject> stories, string? approval) = batch;
        foreach (JsonObject story in stories)
        {
            string body = AsanaText.ToMarkdown(story["text"].AsText(), Comment.MAX_BODY_LENGTH);
            if (body.Length == 0)
                continue;

            if (approval is not null)
                body = $"**{approval}**\n\n{body}".CutTo(Comment.MAX_BODY_LENGTH);

            Comment comment = new() { Task = task, AuthorId = PersonOf(story["created_by"].GidOf()) ?? scope.StarterId, CreatedAt = story["created_at"].AsMoment() ?? scope.Now };
            comment.Write(StoredText.Of(body, markdown));
            _rows.Add(comment);
            foreach (long personId in IdsOf(story["likes"].RecordsOf().Select(like => like["user"].GidOf()), scope.People))
                _rows.Add(new CommentLike { Comment = comment, PersonId = personId });
        }
    }

    private void AddAttachments(TaskItem task, TaskNode node)
    {
        foreach (JsonObject listed in node.Attachments.RecordsOf())
        {
            if (AttachmentOf(listed, task) is { } attachment)
                _rows.Add(attachment);
        }
    }

    private Attachment? AttachmentOf(JsonObject listed, TaskItem task)
    {
        string? gid = listed.GidOf();
        string name = AttachmentName.Clean(listed["name"].AsText() ?? gid ?? string.Empty);
        Attachment attachment = new() { Task = task, Name = name, AddedById = scope.StarterId, AddedAt = listed["created_at"].AsMoment() ?? scope.Now };
        if (listed["host"].AsText() == KEPT_BY_ASANA)
        {
            if (gid is null || !scope.Files.TryGetValue(gid, out StoredFile file))
                return null;

            attachment.StorageKey = file.Key;
            attachment.Size = file.Size;
            attachment.Scan = file.Scan;
            return attachment;
        }

        string? address = (listed["view_url"].AsText() ?? listed["permanent_url"].AsText() ?? listed["download_url"].AsText())?.Trim();
        if (address is null || address.Length > Attachment.MAX_URL_LENGTH || !address.IsWebAddress())
            return null;

        attachment.Url = address;
        return attachment;
    }

    private static DateOnly? DueDayOf(JsonObject task) => DayOf(task["due_on"], task["due_at"]);

    private static DateOnly? StartDayOf(JsonObject task) => DayOf(task["start_on"], task["start_at"]);

    /// <summary>The day <paramref name="day" /> writes, else the one <paramref name="moment" /> falls on; null for neither.</summary>
    private static DateOnly? DayOf(JsonNode? day, JsonNode? moment) => day.AsDay() ?? (moment.AsMoment() is { } at ? DateOnly.FromDateTime(at.UtcDateTime) : null);

    private long? PersonOf(string? gid) => gid is not null && scope.People.TryGetValue(gid, out long id) ? id : null;

    private static IEnumerable<long> IdsOf(IEnumerable<string?> gids, IReadOnlyDictionary<string, long> known) =>
        gids.OfType<string>().Distinct().Where(known.ContainsKey).Select(gid => known[gid]);

    /// <summary>The comment stories to put on a task, each opening with <paramref name="Approval" /> in bold when it is not null.</summary>
    private sealed record CommentBatch(TaskItem Task, IEnumerable<JsonObject> Stories, string? Approval);
}
