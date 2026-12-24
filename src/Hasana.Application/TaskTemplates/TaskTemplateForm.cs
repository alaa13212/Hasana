using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.TaskTemplates;

/// <summary>What saving a Task template asks: everything it holds, and the version the caller changed.</summary>
public sealed class TaskTemplateForm : ICompositeForm
{
    public long TemplateId { get; set; }

    /// <summary>The version of the template the answers replace.</summary>
    public int Version { get; set; }

    [ValidDisplayName(Refusal.MissingTaskTemplateName)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The task the template makes, then its subtasks, each after the one it is under.</summary>
    [MaxCount(Refusal.TooManyTemplateSubtasks, TaskTemplate.MAX_SUBTASKS + 1)]
    public List<TemplateTaskForm> Tasks { get; set; } = new();

    IEnumerable<object> ICompositeForm.Parts => Tasks.SelectMany(task => task.Parts);

    /// <summary>The answers that keep <paramref name="template" /> as it is.</summary>
    public static TaskTemplateForm From(TaskTemplateDetail template) => new()
    {
        TemplateId = template.Id,
        Version = template.Version,
        Name = template.Name,
        Tasks = template.Tasks.Select(TemplateTaskForm.From).ToList(),
    };

    /// <summary>
    ///     Why the tasks, which are one task followed by its subtasks, cannot be made as their dates, Milestone marks, Repeats and dependencies say; null when they can:
    ///     the refusals of <see cref="TemplateTaskForm.CheckDates" />, <see cref="Refusal.RepeatAboveOrBelow" />, <see cref="Refusal.InvalidTemplateTasks" />,
    ///     <see cref="Refusal.DependencyCycle" /> or <see cref="Refusal.DependencyLimitReached" />.
    /// </summary>
    public Refusal? CheckTasks() =>
        Tasks.Select(task => task.CheckDates()).FirstOrDefault(refusal => refusal is not null) ?? CheckRepeats() ?? CheckDependencies();

    private Refusal? CheckRepeats()
    {
        int? repeatingDepth = null;
        foreach (TemplateTaskForm task in Tasks)
        {
            if (task.Depth <= repeatingDepth)
                repeatingDepth = null;

            if (task.Repeat.Kind is null)
                continue;

            if (repeatingDepth is not null)
                return Refusal.RepeatAboveOrBelow;

            repeatingDepth = task.Depth;
        }

        return null;
    }

    private Refusal? CheckDependencies()
    {
        List<long> keys = Tasks.Select(task => task.Key).Where(key => key != 0).ToList();
        HashSet<long> subtaskKeys = Tasks.Skip(1).Select(task => task.Key).Where(key => key != 0).ToHashSet();
        List<(long BlockingKey, long BlockedKey)> links = Tasks.SelectMany(task => task.BlockedBy.Select(link => (link.BlockingKey, task.Key))).ToList();
        if (keys.Distinct().Count() < keys.Count || links.Distinct().Count() < links.Count || links.Any(link => !subtaskKeys.Contains(link.BlockingKey) || !subtaskKeys.Contains(link.BlockedKey)))
            return Refusal.InvalidTemplateTasks;

        if (links.SelectMany(link => new[] { link.BlockingKey, link.BlockedKey }).GroupBy(key => key).Any(ends => ends.Count() > Dependency.MAX_PER_TASK))
            return Refusal.DependencyLimitReached;

        return HasCircle(links) ? Refusal.DependencyCycle : null;
    }

    /// <summary>Whether a task waits on itself through <paramref name="links" />: some stay when every task that waits on none is taken away, again and again.</summary>
    private static bool HasCircle(IReadOnlyList<(long BlockingKey, long BlockedKey)> links)
    {
        while (links.Count > 0)
        {
            HashSet<long> waiting = links.Select(link => link.BlockedKey).ToHashSet();
            List<(long BlockingKey, long BlockedKey)> left = links.Where(link => waiting.Contains(link.BlockingKey)).ToList();
            if (left.Count == links.Count)
                return true;

            links = left;
        }

        return false;
    }
}
