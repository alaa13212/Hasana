using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Forms;

/// <summary>One answer a choice or yes or no question of a <see cref="Form" /> offers.</summary>
[Index(nameof(QuestionId))]
public sealed class FormOption : IWorkRecord, IPositioned
{
    public long Id { get; set; }

    public long QuestionId { get; set; }

    /// <summary>The words of the option; empty for one of a yes or no question.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Which answer to a yes or no question the option is; null for one of a choice question.</summary>
    public bool? IsYes { get; set; }

    /// <summary>Where the option stands in its question, counting from 1.</summary>
    public int Position { get; set; }

    /// <summary>The id of the option of the question's Dropdown field that picking this one sets; null for a question that fills none.</summary>
    public long? FieldOptionId { get; set; }

    /// <summary>The id of the Tag picking the option puts on the task; null for none.</summary>
    public long? TagId { get; set; }

    /// <summary>The id of the section the task goes in when the option is picked; null for the Form's own, and in a question that picks none.</summary>
    public long? SectionId { get; set; }

    /// <summary>Whether the section the option picked was removed, until one, or none, is chosen again.</summary>
    public bool HasLostSection { get; set; }

    public FormQuestion Question { get; set; } = null!;

    public CustomFieldOption? FieldOption { get; set; }

    public Tag? Tag { get; set; }

    public Section? Section { get; set; }
}
