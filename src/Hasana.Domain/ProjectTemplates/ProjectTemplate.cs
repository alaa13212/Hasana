using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
using Hasana.Domain.TaskTemplates;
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
    /// <summary>The id by which what a template holds names the project that will be made from it.</summary>
    public const long NEW_PROJECT_ID = 0;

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

    /// <summary>Whether an approved review completes its task.</summary>
    public bool ShouldCompleteOnApproval { get; set; } = ReviewRules.USUAL.ShouldCompleteOnApproval;

    /// <summary>Whether an Approve still counts once its deliverable is submitted again.</summary>
    public bool ShouldCountStaleApprovals { get; set; }

    /// <summary>Whether a pull request deliverable counts as approved only once it is merged.</summary>
    public bool ShouldRequireMerge { get; set; }

    public Team Team { get; set; } = null!;

    public List<ProjectTemplateSection> Sections { get; set; } = new();

    public List<ProjectTemplateField> Fields { get; set; } = new();

    public List<ProjectTemplateTag> Tags { get; set; } = new();

    public List<ProjectTemplateMember> Members { get; set; } = new();

    public List<ProjectTemplatePortfolio> Portfolios { get; set; } = new();

    /// <summary>The people every review of the projects made from the template takes an Approve from.</summary>
    public List<ProjectTemplateRequiredReviewer> RequiredReviewers { get; set; } = new();

    public List<ProjectTemplateRole> Roles { get; set; } = new();

    /// <summary>The Forms and Rules of the projects made from the template.</summary>
    public List<ProjectTemplatePart> Parts { get; set; } = new();

    /// <summary>The Task templates of the projects made from the template.</summary>
    public List<TaskTemplate> TaskTemplates { get; set; } = new();

    /// <summary>The Named views of the projects made from the template, their default among them.</summary>
    public List<SavedView> Views { get; set; } = new();

    /// <summary>How the Work reviews of the projects made from the template count.</summary>
    public ReviewRules ReviewRules => new(ShouldCompleteOnApproval, ShouldCountStaleApprovals, ShouldRequireMerge);

    /// <summary>Has the Work reviews of the projects made from the template count as <paramref name="rules" /> say.</summary>
    public void ReviewBy(ReviewRules rules) => (ShouldCompleteOnApproval, ShouldCountStaleApprovals, ShouldRequireMerge) = rules;

    /// <summary>Replaces the description.</summary>
    public void Describe(StoredText description)
    {
        Description = description.Value;
        DescriptionVersion++;
    }
}
