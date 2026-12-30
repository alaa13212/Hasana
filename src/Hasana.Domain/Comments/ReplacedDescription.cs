using Hasana.Domain.Activity;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Templates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Comments;

/// <summary>A change of a description that replaced words somebody else had saved; it goes with the change.</summary>
[Index(nameof(EditorId))]
public sealed class ReplacedDescription
{
    public long Id { get; set; }

    /// <summary>The id of the editor the change was written in; null for a save no editor numbers.</summary>
    public Guid? EditorId { get; set; }

    public long? TaskRevisionId { get; set; }

    public long? ProjectRevisionId { get; set; }

    public long? GoalRevisionId { get; set; }

    public long? TemplateChangeId { get; set; }

    /// <summary>The change, of a task's description; null for one of anything else.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public DescriptionRevision? TaskRevision { get; set; }

    /// <summary>The change, of a Project description; null for one of anything else.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public ProjectDescriptionRevision? ProjectRevision { get; set; }

    /// <summary>The change, of a goal's description; null for one of anything else.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public GoalDescriptionRevision? GoalRevision { get; set; }

    /// <summary>The change, of a template's description; null for one of anything else.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public TemplateDescriptionChange? TemplateChange { get; set; }

    /// <summary>The descriptions before and after, which must be loaded.</summary>
    public IDescriptionRevision Revision => TaskRevision ?? ProjectRevision ?? GoalRevision ?? (IDescriptionRevision?)TemplateChange ?? throw new InvalidOperationException("The change is not loaded.");

    /// <summary>The replacement that <paramref name="revision" />, which may not be saved yet, made in the editor of <paramref name="turn" />.</summary>
    public static ReplacedDescription Of(IDescriptionRevision revision, SaveTurn turn) => new()
    {
        EditorId = turn.IsNumbered ? turn.EditorId : null,
        TaskRevision = revision as DescriptionRevision,
        ProjectRevision = revision as ProjectDescriptionRevision,
        GoalRevision = revision as GoalDescriptionRevision,
        TemplateChange = revision as TemplateDescriptionChange,
    };
}
