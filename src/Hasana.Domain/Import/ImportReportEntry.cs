using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Goals;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Import;

/// <summary>One line of a load's Import report: something Asana held that did not arrive as it was.</summary>
public sealed class ImportReportEntry
{
    /// <summary>The longest name kept of what was lost or changed.</summary>
    public const int MAX_SUBJECT_LENGTH = TaskItem.MAX_NAME_LENGTH;

    public long Id { get; set; }

    public long LoadId { get; set; }

    public ImportReportKind Kind { get; set; }

    /// <summary>The Asana id of the project, portfolio or goal the entry is about; empty for one about the whole load.</summary>
    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string SourceGid { get; set; } = string.Empty;

    /// <summary>The name the project, portfolio or goal arrived with, or has in Asana when it was left out; empty for an entry about the whole load.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string SourceName { get; set; } = string.Empty;

    /// <summary>The name of what was lost or changed, such as a milestone or a person, or the figure Asana showed for a goal; null when it has none.</summary>
    [StringLength(MAX_SUBJECT_LENGTH)] public string? Subject { get; set; }

    /// <summary>The Asana id of a milestone made a task; null for other entries.</summary>
    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string? SubjectGid { get; set; }

    /// <summary>The name of the task that the one named by <see cref="Subject" /> waits on, for a dropped dependency; null for other entries.</summary>
    [StringLength(MAX_SUBJECT_LENGTH)] public string? WaitsOn { get; set; }

    /// <summary>How far an automatic goal was in Asana when Asana showed no figure for <see cref="Subject" /> to hold; null for other entries and for nowhere.</summary>
    public GoalStanding? AsanaFigure { get; set; }

    /// <summary>How far an automatic goal is as it arrived, beside its figure in Asana; null for other entries and for a goal nothing counts towards.</summary>
    public GoalStanding? Figure { get; set; }

    /// <summary>The day Asana gave to what was lost or changed; null for none.</summary>
    public DateOnly? Date { get; set; }

    public ImportLoad Load { get; set; } = null!;
}
