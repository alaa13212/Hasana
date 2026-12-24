using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Positions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Forms;

/// <summary>One question of a <see cref="Form" />, or a heading between its questions.</summary>
[Index(nameof(FormId), nameof(Position))]
public sealed class FormQuestion : IWorkRecord, IPositioned
{
    public const int MAX_LABEL_LENGTH = 500;
    public const int MAX_HELP_LENGTH = 1000;

    public long Id { get; set; }

    public long FormId { get; set; }

    public FormQuestionKind Kind { get; set; }

    /// <summary>What part of the task the answer fills.</summary>
    public FormAnswerPlace Fills { get; set; }

    /// <summary>The words of the question or heading.</summary>
    [StringLength(MAX_LABEL_LENGTH)] public string Label { get; set; } = string.Empty;

    /// <summary>The plain text under the question or heading; empty for none.</summary>
    [StringLength(MAX_HELP_LENGTH)] public string HelpText { get; set; } = string.Empty;

    public bool IsRequired { get; set; }

    /// <summary>Where the question stands in its form, counting from 1.</summary>
    public int Position { get; set; }

    public Form Form { get; set; } = null!;
}
