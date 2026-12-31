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

    /// <summary>How many tasks a subtask may have above it; one that lies deeper in Asana is made at this depth.</summary>
    private const int MAX_SUBTASK_DEPTH = 50;

    private readonly List<IWorkRecord> _rows = new();

    private readonly Dictionary<(TaskItem Parent, SubtaskSection? Section), int> _lastPositions = new();

    private readonly ImportedReview _reviews = new(scope);

    private readonly ImportReport _report = new(scope.Source);

    /// <summary>The tasks the report lists for comments without an author.</summary>
    private readonly HashSet<TaskItem> _tasksReportedForAuthors = new();

    /// <summary>The tasks built that the load had made already, whose losses the report lists once.</summary>
    private readonly HashSet<TaskItem> _madeAgain = new();

    /// <summary>The rows built so far, each task with its comments, likes, attachments and the rest as a row of its own.</summary>
    public IReadOnlyList<IWorkRecord> Rows => _rows;

    /// <summary>What did not arrive as Asana held it among what was built so far.</summary>
    public IReadOnlyList<ImportReportEntry> Report => _report.Entries;

    /// <summary>Builds a task listed in the project, in the section Asana puts it in, and every subtask below it.</summary>
    public void AddListed(TaskTree tree)
    {
        TaskNode node = tree.Root;
        TaskItem task = AddTask(node, null);
        long? sectionId = SectionOf(node.Task);
        task.Homes.Add(new TaskHome { ProjectId = scope.ProjectId, SectionId = sectionId, Position = scope.NextHomePosition(sectionId) });
        HashSet<string> taken = [node.Gid];
        Queue<(TaskItem Task, TaskNode Node)> made = new([(task, node)]);
        while (made.TryDequeue(out (TaskItem Task, TaskNode Node) parent))
        {
            List<TaskNode> subtasks = tree.SubtasksOf(parent.Node).Where(subtask => !taken.Contains(subtask.Gid) && scope.TryPlaceUnder(subtask.Gid, parent.Node.Gid) && taken.Add(subtask.Gid)).ToList();
            foreach ((TaskItem Task, TaskNode Node) subtask in AddSubtasks(parent.Task, subtasks))
                made.Enqueue(subtask);
        }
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

        ReportLostDurations(node);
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
        if (!scope.MadeGids.Add(node.Gid))
            _madeAgain.Add(task);

        if (node.IsApproval)
            ReportOf(task, new ReportedLoss(ImportedReview.LossOf(node), task.Name));

        foreach (RefusedList list in scope.RefusedLists[node.Gid])
            ReportOf(task, new ReportedLoss(list.Loss, task.Name));

        if (node.IsMilestone)
            ArriveAsMilestone(task);

        if (StartDayOf(json) is { } start && task.SetStartDate(start) != StartDateFault.None)
            ReportStartDate(task, start);

        IReadOnlyList<Attachment> attachments = BuildAttachments(node, task);
        task.Describe(StoredText.Of(scope.MarkdownOf(node, AsanaWriting.NotesOf(json)).CutMarkdownTo(TaskItem.MAX_DESCRIPTION_LENGTH), markdown));
        if (parent is not null)
            task.Ancestors = parent.Ancestors.Select(above => new TaskAncestor { Ancestor = above.Ancestor }).Append(new TaskAncestor { Ancestor = parent }).ToList();

        if (PersonOf(json["assignee"].GidOf()) is { } assigneeId)
            task.Place(new AssignedPlacement(new AssignmentPlacement(scope.TeamId, assigneeId), null, created));

        _rows.Add(task);
        _rows.Add(new TaskActivity
        {
            Task = task,
            ActorId = scope.StarterId,
            At = scope.Now,
            Kind = ActivityKind.ImportedFromAsana,
            AssigneeId = task.AssigneeId,
            AssigneeTeamId = task.AssigneeTeamId,
        });
        AddFollowers(task, json);
        AddTags(task, node);
        AddLikes(task, json);
        AddFieldValues(task, json);
        ReportLostDurations(node);
        AddComments(new CommentBatch(task, node, node.Comments, null));
        _rows.AddRange(attachments);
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

    /// <summary>Builds what <paramref name="subtasks" /> become on <paramref name="parent" />: its review, its sections and its subtasks, which go beside it when it is as deep as a subtask may be. Answers the tasks made.</summary>
    private List<(TaskItem Task, TaskNode Node)> AddSubtasks(TaskItem parent, List<TaskNode> subtasks)
    {
        bool isDeepest = parent.Ancestors.Count == MAX_SUBTASK_DEPTH;
        TaskItem holder = isDeepest ? parent.Parent! : parent;
        List<(TaskItem Task, TaskNode Node)> made = new();
        SubtaskSection? section = null;
        int sectionPosition = 0;
        List<TaskNode> approvals = new();
        foreach (TaskNode child in subtasks)
        {
            if (_reviews.IsMatched(child))
            {
                approvals.Add(child);
                _rows.AddRange(BuildAttachments(child, parent));
                AddApprovalComments(parent, child);
                foreach (RefusedList list in scope.RefusedLists[child.Gid].Where(list => list.Kind != RawItemKind.Subtasks))
                    ReportOf(parent, new ReportedLoss(list.Loss, ImportedReview.NameOf(child)));

                continue;
            }

            if (child.Task["resource_subtype"].AsText() == SECTION_SUBTYPE)
            {
                section = new SubtaskSection { Task = parent, Name = child.Task["name"].AsName(DisplayName.MAX_LENGTH), Position = ++sectionPosition };
                _rows.Add(section);
                continue;
            }

            TaskItem subtask = AddTask(child, holder);
            subtask.Section = isDeepest ? null : section;
            subtask.Position = _lastPositions[(holder, subtask.Section)] = _lastPositions.GetValueOrDefault((holder, subtask.Section)) + 1;
            made.Add((subtask, child));
        }

        if (approvals.Count > 0)
            _rows.AddRange(_reviews.Build(parent, approvals));

        return made;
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

    private IEnumerable<TaskFieldValue> FieldValuesOf(JsonObject json) => new FieldReader(scope.Fields, scope.Calendar).AnswersIn(json).Select(value => TaskFieldValue.From(value.FieldId, value.Answer));

    /// <summary>Reports each duration of the task that no field can hold, once for each field of the project.</summary>
    private void ReportLostDurations(TaskNode node)
    {
        foreach ((long fieldId, string? name) in new FieldReader(scope.Fields, scope.Calendar).LostDurationsIn(node.Task))
        {
            if (scope.ReportedDurations.Add((node.Gid, fieldId)))
                _report.Add(new ReportedLoss(ImportReportKind.TaskDurationDropped, name) { Gid = node.Gid });
        }
    }

    /// <summary>The comments of an approval that its review does not use, on the approval's parent task.</summary>
    private void AddApprovalComments(TaskItem parent, TaskNode approval)
    {
        JsonObject? used = ImportedReview.UsedStory(approval);
        AddComments(new CommentBatch(parent, approval, approval.Comments.Where(story => !ReferenceEquals(story, used)), ImportedReview.NameOf(approval)));
    }

    private void AddComments(CommentBatch batch)
    {
        (TaskItem task, TaskNode node, IEnumerable<JsonObject> stories, string? approval) = batch;
        string heading = approval is null ? string.Empty : $"**{approval.ToMarkdownLine()}**\n\n";
        foreach (JsonObject story in stories)
        {
            string body = scope.MarkdownOf(node, AsanaWriting.TextOf(story)).CutMarkdownTo(Comment.MAX_BODY_LENGTH - heading.Length);
            if (body.Length == 0)
                continue;

            body = heading + body;

            long? authorId = PersonOf(story["created_by"].GidOf());
            if (authorId is null && _tasksReportedForAuthors.Add(task))
                ReportOf(task, new ReportedLoss(ImportReportKind.CommentAuthorMissing, task.Name));

            Comment comment = new() { Task = task, AuthorId = authorId, CreatedAt = story["created_at"].AsMoment() ?? scope.Now };
            comment.Write(StoredText.Of(body, markdown));
            comment.Mentions.AddRange(comment.Body.Mentions().Select(link => link.ToMention()));
            _rows.Add(comment);
            foreach (long personId in IdsOf(story["likes"].RecordsOf().Select(like => like["user"].GidOf()), scope.People))
                _rows.Add(new CommentLike { Comment = comment, PersonId = personId });
        }
    }

    /// <summary>Makes the attachments of <paramref name="node" /> that arrive, on <paramref name="task" />, and notes them on the node, so that the texts written after can show them.</summary>
    private List<Attachment> BuildAttachments(TaskNode node, TaskItem task)
    {
        List<Attachment> built = new();
        foreach (JsonObject listed in node.Attachments.RecordsOf())
        {
            if (scope.AttachmentOf(listed) is not { } attachment)
            {
                ReportOf(task, new ReportedLoss(ImportReportKind.TaskFileDropped, listed["name"].AsText() ?? listed.GidOf()));
                continue;
            }

            attachment.Task = task;
            built.Add(attachment);
            if (listed.GidOf() is { } gid)
                node.ArrivedAttachments.TryAdd(gid, attachment);
        }

        return built;
    }

    /// <summary>Reports that <paramref name="task" /> lost its start date <paramref name="start" />: a Milestone's always, another task's unless the load made that task before.</summary>
    private void ReportStartDate(TaskItem task, DateOnly start)
    {
        ReportedLoss loss = new(ImportReportKind.TaskStartDateDropped, task.Name, start);
        if (task.IsMilestone)
            _report.Add(loss with { Gid = task.AsanaGid });
        else
            ReportOf(task, loss);
    }

    /// <summary>Reports <paramref name="loss" /> as one of <paramref name="task" />, unless the load made that task before.</summary>
    private void ReportOf(TaskItem task, ReportedLoss loss)
    {
        if (!_madeAgain.Contains(task))
            _report.Add(loss with { Gid = task.AsanaGid });
    }

    private static DateOnly? DueDayOf(JsonObject task) => DayOf(task["due_on"], task["due_at"]);

    private static DateOnly? StartDayOf(JsonObject task) => DayOf(task["start_on"], task["start_at"]);

    /// <summary>The day <paramref name="day" /> writes, else the one <paramref name="moment" /> falls on; null for neither.</summary>
    private static DateOnly? DayOf(JsonNode? day, JsonNode? moment) => day.AsDay() ?? (moment.AsMoment() is { } at ? DateOnly.FromDateTime(at.UtcDateTime) : null);

    private long? PersonOf(string? gid) => gid is not null && scope.People.TryGetValue(gid, out long id) ? id : null;

    private static IEnumerable<long> IdsOf(IEnumerable<string?> gids, IReadOnlyDictionary<string, long> known) =>
        gids.OfType<string>().Distinct().Where(known.ContainsKey).Select(gid => known[gid]);

    /// <summary>The comment stories of <paramref name="Node" /> to put on a task, each opening with <paramref name="Approval" /> in bold when it is not null.</summary>
    private sealed record CommentBatch(TaskItem Task, TaskNode Node, IEnumerable<JsonObject> Stories, string? Approval);
}
