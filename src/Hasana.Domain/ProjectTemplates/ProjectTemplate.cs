using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Comments;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.ProjectTemplates;

/// <summary>A team's saved setup for new projects of one kind, which holds no tasks and to which no project keeps a tie.</summary>
[Index(nameof(TeamId))]
[Index(nameof(CreatedById))]
[Index(nameof(ChangedById))]
public sealed class ProjectTemplate : INamed
{
    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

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

    public ShiftMode ShiftMode { get; set; }

    /// <summary>The Status cadence of the projects made from a template for a Delivery project.</summary>
    public StatusCadence StatusCadence { get; set; } = StatusCadence.EveryTwoWeeks;

    public DateTimeOffset CreatedAt { get; set; }

    public long CreatedById { get; set; }

    /// <summary>When the template was last changed; null for one never changed.</summary>
    public DateTimeOffset? ChangedAt { get; private set; }

    /// <summary>The id of the person who changed the template last; null for one never changed.</summary>
    public long? ChangedById { get; private set; }

    /// <summary>How many times the template was changed.</summary>
    public int Version { get; private set; }

    public Team Team { get; set; } = null!;

    public Person CreatedBy { get; set; } = null!;

    public Person? ChangedBy { get; set; }

    public List<ProjectTemplateSection> Sections { get; set; } = new();

    public List<ProjectTemplateField> Fields { get; set; } = new();

    public List<ProjectTemplateTag> Tags { get; set; } = new();

    public List<ProjectTemplateMember> Members { get; set; } = new();

    public List<ProjectTemplatePortfolio> Portfolios { get; set; } = new();

    /// <summary>The Named views of the projects made from the template, their default among them.</summary>
    public List<SavedView> Views { get; set; } = new();

    /// <summary>Replaces the description.</summary>
    public void Describe(StoredText description) => Description = description.Value;

    /// <summary>Records that the person with <paramref name="personId" /> changed the template at <paramref name="at" />.</summary>
    public void MarkChanged(long personId, DateTimeOffset at)
    {
        ChangedById = personId;
        ChangedAt = at;
        Version++;
    }
}
