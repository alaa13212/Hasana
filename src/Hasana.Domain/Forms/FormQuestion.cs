using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Positions;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Forms;

/// <summary>One question of a <see cref="Form" />, or a heading between its questions.</summary>
[Index(nameof(FormId), nameof(Position))]
public sealed class FormQuestion : IWorkRecord, IPositioned
{
    public const int MAX_LABEL_LENGTH = 500;
    public const int MAX_HELP_LENGTH = 1000;
    public const int MAX_OPTIONS = 100;
    public const int MAX_FILES = 20;

    public long Id { get; set; }

    public long FormId { get; set; }

    public FormQuestionKind Kind { get; set; }

    /// <summary>What part of the task the answer fills.</summary>
    public FormAnswerPlace Fills { get; set; }

    /// <summary>The id of the Custom field the answer fills; null for a question that fills none.</summary>
    public long? CustomFieldId { get; set; }

    /// <summary>The words of the question or heading.</summary>
    [StringLength(MAX_LABEL_LENGTH)] public string Label { get; set; } = string.Empty;

    /// <summary>The plain text under the question or heading; empty for none.</summary>
    [StringLength(MAX_HELP_LENGTH)] public string HelpText { get; set; } = string.Empty;

    public bool IsRequired { get; set; }

    /// <summary>Whether the option picked says which section the task goes in.</summary>
    public bool IsSectionPicker { get; set; }

    /// <summary>The smallest number the answer may be; null for any.</summary>
    public decimal? MinNumber { get; set; }

    /// <summary>The largest number the answer may be; null for any.</summary>
    public decimal? MaxNumber { get; set; }

    /// <summary>Whether the answer may be a whole number only.</summary>
    public bool IsWholeNumber { get; set; }

    /// <summary>The most characters of a text answer; null for as many as its kind has room for.</summary>
    public int? MaxCharacters { get; set; }

    /// <summary>Where the question stands in its form, counting from 1.</summary>
    public int Position { get; set; }

    public Form Form { get; set; } = null!;

    public CustomField? CustomField { get; set; }

    /// <summary>The options of a choice or yes or no question, by <see cref="FormOption.Position" />.</summary>
    public List<FormOption> Options { get; set; } = new();

    /// <summary>The options of one earlier question that show this one; none when it always shows.</summary>
    public List<FormCondition> Conditions { get; set; } = new();

    public FormAnswerLimits Limits => new(MinNumber, MaxNumber, IsWholeNumber, MaxCharacters);
}
