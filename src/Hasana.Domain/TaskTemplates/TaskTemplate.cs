using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Attachments;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Templates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.TaskTemplates;

/// <summary>A task of one project, or of the projects made from one project template, saved with its subtasks to make new tasks from, to which no task keeps a tie.</summary>
[Index(nameof(ProjectId))]
[Index(nameof(ProjectTemplateId))]
[Index(nameof(CreatedById))]
[Index(nameof(ChangedById))]
[Index(nameof(ImportLoadId), nameof(AsanaGid))]
public sealed class TaskTemplate : TemplateBase, IWorkRecord, IImported
{
    public const int MAX_PER_PROJECT = 50;

    /// <summary>The most subtasks a template holds, those of every depth together.</summary>
    public const int MAX_SUBTASKS = 100;

    /// <summary>The most Working days after the day of use that a date of a template falls.</summary>
    public const int MAX_DAYS_AFTER_USE = 999;

    /// <summary>The id of the project the template belongs to; null for one of a project template.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The id of the project template that gives the template to the projects made from it; null for one of a project.</summary>
    public long? ProjectTemplateId { get; set; }

    public long? ImportLoadId { get; set; }

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string? AsanaGid { get; set; }

    /// <summary>The id its tasks name the project it makes tasks in by.</summary>
    [NotMapped]
    public long HomeId => ProjectId ?? ProjectTemplate.NEW_PROJECT_ID;

    /// <summary>The kind of the project it makes tasks in; what it belongs to must be loaded.</summary>
    [NotMapped]
    public ProjectKind HomeKind => Project?.Kind ?? ProjectTemplate!.Kind;

    public Project? Project { get; set; }

    public ProjectTemplate? ProjectTemplate { get; set; }

    public ImportLoad? ImportLoad { get; set; }

    /// <summary>The task the template makes and its subtasks, each after the one it is under, by <see cref="TaskTemplateTask.Position" />.</summary>
    public List<TaskTemplateTask> Tasks { get; set; } = new();

    /// <summary>The files and links on its tasks, its Text pictures and the uploads for it that no save took yet.</summary>
    public List<Attachment> Attachments { get; set; } = new();

    /// <summary>Whether <paramref name="depths" /> are those of one task followed by its subtasks, none deeper than one step under the one before it.</summary>
    public static bool IsOutline(IReadOnlyList<int> depths) =>
        depths.Count > 0 && depths[0] == 0 && depths.Skip(1).Zip(depths, (depth, before) => depth >= 1 && depth <= before + 1).All(isPlaced => isPlaced);

    /// <summary>The projects each task of an outline lives in: the one with <paramref name="projectId" />, those that list the task itself and those that list a task above it.</summary>
    public static IReadOnlyList<IReadOnlySet<long>> ProjectsAlong(IEnumerable<(int Depth, IEnumerable<long> ProjectIds)> outline, long projectId)
    {
        List<IReadOnlySet<long>> found = new();
        List<IReadOnlySet<long>> path = new();
        foreach ((int depth, IEnumerable<long> own) in outline)
        {
            path.RemoveRange(depth, path.Count - depth);
            path.Add(own.Concat(path.Count == 0 ? [projectId] : path[^1]).ToHashSet());
            found.Add(path[^1]);
        }

        return found;
    }
}
