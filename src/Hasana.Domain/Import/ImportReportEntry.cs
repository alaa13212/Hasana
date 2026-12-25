using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Import;

/// <summary>One line of a load's Import report: something Asana held that did not arrive as it was.</summary>
public sealed class ImportReportEntry
{
    /// <summary>The longest name kept of what was lost or changed.</summary>
    public const int MAX_SUBJECT_LENGTH = TaskItem.MAX_NAME_LENGTH;

    /// <summary>The longest figure kept of a goal in Hasana.</summary>
    public const int MAX_FIGURE_LENGTH = 100;

    public long Id { get; set; }

    public long LoadId { get; set; }

    public ImportReportKind Kind { get; set; }

    /// <summary>The Asana id of the project, portfolio or goal the entry is about; empty for one about the whole load.</summary>
    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string SourceGid { get; set; } = string.Empty;

    /// <summary>The name the project, portfolio or goal arrived with, or has in Asana when it was left out; empty for an entry about the whole load.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string SourceName { get; set; } = string.Empty;

    /// <summary>The name of what was lost or changed, such as a milestone or a person, or the figure a goal was at in Asana; null when it has none.</summary>
    [StringLength(MAX_SUBJECT_LENGTH)] public string? Subject { get; set; }

    /// <summary>The Asana id of a milestone made a task; null for other entries.</summary>
    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string? SubjectGid { get; set; }

    /// <summary>The name of the task that the one named by <see cref="Subject" /> waits on, for a dropped dependency; null for other entries.</summary>
    [StringLength(MAX_SUBJECT_LENGTH)] public string? WaitsOn { get; set; }

    /// <summary>The figure an automatic goal arrived at, beside the one it was at in Asana, which <see cref="Subject" /> holds; null for other entries and for a goal nothing counts towards.</summary>
    [StringLength(MAX_FIGURE_LENGTH)] public string? Figure { get; set; }

    /// <summary>The day Asana gave to what was lost or changed; null for none.</summary>
    public DateOnly? Date { get; set; }

    public ImportLoad Load { get; set; } = null!;
}
