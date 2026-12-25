using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Positions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.ProjectTemplates;

/// <summary>A Form or a Rule that the projects made from a template start with. In the template it takes no answers and runs on nothing.</summary>
[Index(nameof(ProjectTemplateId), nameof(Kind), nameof(Position))]
[Index(nameof(SavedById))]
public sealed class ProjectTemplatePart : INamed, IPositioned
{
    /// <summary>The id that stands for the Form with part id 0, above that of every Form of a project.</summary>
    public const long FIRST_FORM_ID = 1L << 62;

    public long Id { get; set; }

    public long ProjectTemplateId { get; set; }

    public ProjectTemplatePartKind Kind { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Where the part stands among those of its kind in the template, counting from 1.</summary>
    public int Position { get; set; }

    /// <summary>Whether a Rule is on in a new project, or whether opening a Form there offers it too.</summary>
    public bool IsOn { get; set; }

    /// <summary>What the part holds, as its builder saves it. It names the sections, fields and roles of the template.</summary>
    [Column(TypeName = "jsonb")]
    public string Content { get; private set; } = string.Empty;

    /// <summary>How many times <see cref="Content" /> was saved.</summary>
    public int Version { get; private set; }

    /// <summary>The id of the person who saved <see cref="Content" /> last.</summary>
    public long SavedById { get; private set; }

    public DateTimeOffset SavedAt { get; private set; }

    public ProjectTemplate ProjectTemplate { get; set; } = null!;

    public Person SavedBy { get; set; } = null!;

    /// <summary>The id by which the Rules and views of the template name the Form.</summary>
    public long FormId => FIRST_FORM_ID + Id;

    /// <summary>Replaces what the part holds.</summary>
    public void Save(ProjectTemplatePartSave save)
    {
        (Content, SavedById, SavedAt) = save;
        Version++;
    }
}
