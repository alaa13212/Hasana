using System.Text.Json.Nodes;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Builds the Task template a crawled task template becomes, adding nothing to the database, and tells <paramref name="report" /> what it does not keep.</summary>
/// <param name="scope">The project it is made for, with the people and files its tasks name.</param>
/// <param name="activeIds">The ids of the people of the scope who are active.</param>
internal sealed class TaskTemplateBuilder(BuildScope scope, IReadOnlySet<long> activeIds, ImportReport report, IMarkdownText markdown)
{
    /// <summary>The attachments of the templates built so far.</summary>
    public List<Attachment> Attachments { get; } = new();

    /// <summary>Builds the template of <paramref name="source" />.</summary>
    public TaskTemplate Build(TemplateSource source)
    {
        TaskTemplate template = new()
        {
            ProjectId = scope.ProjectId,
            Name = source.Name,
            CreatedAt = scope.Now,
            CreatedById = scope.StarterId,
            ImportLoadId = scope.Source.LoadId,
            AsanaGid = source.Gid,
        };
        report.Add(LossOf(ImportReportKind.TaskTemplateAssignsNobody));
        foreach (TemplateNode node in source.Outline)
        {
            if (node.IsHeading || template.Tasks.Count > TaskTemplate.MAX_SUBTASKS)
                report.Add(LossOf(ImportReportKind.TaskTemplateSubtaskDropped, node.Name));
            else
                AddTask(template, node);
        }

        return template;

        ReportedLoss LossOf(ImportReportKind kind, string? subject = null) => new(kind, subject) { Template = source.Name };
    }

    private void AddTask(TaskTemplate template, TemplateNode node)
    {
        string name = node.Name.AsPlainName(TaskItem.MAX_NAME_LENGTH);
        TaskTemplateTask task = new() { TaskTemplate = template, Position = template.Tasks.Count + 1, Depth = node.Depth, Name = name.Length == 0 ? template.Name : name };
        template.Tasks.Add(task);
        SetKind(task, node);
        SetDays(task, node);
        IReadOnlyDictionary<string, Attachment> arrived = AddAttachments(task, node);
        task.Describe(StoredText.Of(scope.MarkdownOf(node.Writing, arrived).CutMarkdownTo(TaskItem.MAX_DESCRIPTION_LENGTH), markdown));
        AddFollowers(task, node);
        AddFields(task, node);
        if (node.Task["dependencies"].RecordsOf().Any())
            Report(task, new ReportedLoss(ImportReportKind.TaskTemplateDependenciesDropped, SubtaskNameOf(task)));
    }

    /// <summary>Marks <paramref name="task" /> a Milestone in a Delivery project; a Backlog keeps it an ordinary task, as an approval always becomes.</summary>
    private void SetKind(TaskTemplateTask task, TemplateNode node)
    {
        if (node.IsApproval)
            Report(task, new ReportedLoss(ImportReportKind.TaskTemplateApprovalDropped, SubtaskNameOf(task)));

        task.IsMilestone = node.IsMilestone && scope.ProjectKind == ProjectKind.Delivery;
        if (node.IsMilestone && !task.IsMilestone)
            Report(task, new ReportedLoss(ImportReportKind.TaskTemplateMilestoneDropped, SubtaskNameOf(task)));
    }

    /// <summary>Gives <paramref name="task" /> its days in Working days, up to the most a template keeps, without a start that no task can have.</summary>
    private void SetDays(TaskTemplateTask task, TemplateNode node)
    {
        int? due = WorkingDaysOf(node.Task["relative_due_on"]);
        task.DueAfter = Kept(due);
        if (due > TaskTemplate.MAX_DAYS_AFTER_USE)
            Report(task, new ReportedLoss(ImportReportKind.TaskTemplateDaysShortened, SubtaskNameOf(task)));

        if (WorkingDaysOf(node.Task["relative_start_on"]) is not { } start)
            return;

        if (task.IsMilestone || due is null || start > due)
            Report(task, new ReportedLoss(ImportReportKind.TaskTemplateStartDateDropped, SubtaskNameOf(task)));
        else
            task.StartAfter = Kept(start);

        static int? Kept(int? days) => days > TaskTemplate.MAX_DAYS_AFTER_USE ? TaskTemplate.MAX_DAYS_AFTER_USE : days;
    }

    /// <summary>The Working days that <paramref name="days" />, a count of all days, holds; null for none.</summary>
    private int? WorkingDaysOf(JsonNode? days) =>
        days.AsNumber() is { } count and >= 0 ? scope.Calendar.WorkingDaysAmong((int)Math.Min(count, int.MaxValue)) : null;

    /// <summary>Adds the attachments of <paramref name="node" /> that arrive to <paramref name="task" />; what they became, by Asana id.</summary>
    private Dictionary<string, Attachment> AddAttachments(TaskTemplateTask task, TemplateNode node)
    {
        Dictionary<string, Attachment> arrived = new();
        foreach (JsonObject listed in node.Attachments)
        {
            if (scope.AttachmentOf(listed) is not { } attachment)
            {
                Report(task, new ReportedLoss(ImportReportKind.TaskTemplateFileDropped, listed["name"].AsText()));
                continue;
            }

            (attachment.TaskTemplate, attachment.TaskTemplateTask) = (task.TaskTemplate, task);
            Attachments.Add(attachment);
            if (listed.GidOf() is { } gid)
                arrived.TryAdd(gid, attachment);
        }

        return arrived;
    }

    private void AddFollowers(TaskTemplateTask task, TemplateNode node)
    {
        foreach (AsanaPerson follower in node.Followers.DistinctBy(follower => follower.Gid))
        {
            if (!scope.People.TryGetValue(follower.Gid, out long personId) || !activeIds.Contains(personId))
                Report(task, new ReportedLoss(ImportReportKind.TaskTemplateFollowerDropped, follower.Name));
            else if (task.Followers.All(added => added.PersonId != personId))
                task.Followers.Add(new TemplateTaskFollower { PersonId = personId });
        }
    }

    private void AddFields(TaskTemplateTask task, TemplateNode node)
    {
        FieldReader reader = new(scope.Fields, scope.Calendar);
        task.Fields.AddRange(reader.AnswersIn(node.Task).DistinctBy(value => value.FieldId).Select(value => TemplateTaskField.Of(value.FieldId, value.Answer)));
        foreach ((long _, string? name) in reader.LostDurationsIn(node.Task).DistinctBy(lost => lost.FieldId))
            Report(task, new ReportedLoss(ImportReportKind.TaskTemplateDurationDropped, name));

        foreach (JsonObject value in node.Task["custom_fields"].RecordsOf())
        {
            if (value["display_value"].AsText() is { Length: > 0 } && (value.GidOf() is not { } gid || !scope.Fields.ContainsKey(gid)))
                Report(task, new ReportedLoss(ImportReportKind.TaskTemplateFieldDropped, value["name"].AsText()));
        }
    }

    /// <summary>The name of <paramref name="task" /> when it is a subtask; null for the task its template makes.</summary>
    private static string? SubtaskNameOf(TaskTemplateTask task) => task.Depth == 0 ? null : task.Name;

    private void Report(TaskTemplateTask task, ReportedLoss loss) => report.Add(loss with { Template = task.TaskTemplate.Name });
}
