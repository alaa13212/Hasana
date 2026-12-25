using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Templates;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.ProjectTemplates;

/// <summary>A team's saved setup for new projects of one kind, which holds no tasks and to which no project keeps a tie.</summary>
[Index(nameof(TeamId))]
[Index(nameof(CreatedById))]
[Index(nameof(ChangedById))]
public sealed class ProjectTemplate : TemplateBase, IDescribed
{
    /// <summary>The kind of the projects made from the template.</summary>
    public ProjectKind Kind { get; set; }

    /// <summary>Who may read and use the template: everyone when Public, whoever works on the owning team's projects when Private.</summary>
    public ItemVisibility Visibility { get; set; }

    /// <summary>The id of the team that owns the template.</summary>
    public long TeamId { get; set; }

    /// <summary>The Visibility of the projects made from the template.</summary>
    public ItemVisibility ProjectVisibility { get; set; }

    /// <summary>The Project description of the projects made from the template, as Markdown.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>How many times the description was written.</summary>
    public int DescriptionVersion { get; private set; }

    /// <summary>The last save of the description that an editor numbered.</summary>
    public SaveTurn DescriptionTurn { get; set; } = new();

    public ShiftMode ShiftMode { get; set; }

    /// <summary>The Status cadence of the projects made from a template for a Delivery project.</summary>
    public StatusCadence StatusCadence { get; set; } = StatusCadence.EveryTwoWeeks;

    public Team Team { get; set; } = null!;

    public List<ProjectTemplateSection> Sections { get; set; } = new();

    public List<ProjectTemplateField> Fields { get; set; } = new();

    public List<ProjectTemplateTag> Tags { get; set; } = new();

    public List<ProjectTemplateMember> Members { get; set; } = new();

    public List<ProjectTemplatePortfolio> Portfolios { get; set; } = new();

    /// <summary>The Named views of the projects made from the template, their default among them.</summary>
    public List<SavedView> Views { get; set; } = new();

    /// <summary>Replaces the description.</summary>
    public void Describe(StoredText description)
    {
        Description = description.Value;
        DescriptionVersion++;
    }
}
