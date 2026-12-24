namespace Hasana.Application.Forms;

/// <summary>The answer to one question of a Form, only the part of the question's kind set.</summary>
public sealed class SubmittedAnswer
{
    public long QuestionId { get; set; }

    /// <summary>The answer to a text question: a line of plain text, or the Rich text of a long one.</summary>
    public string? Text { get; set; }

    public decimal? Number { get; set; }

    public DateOnly? Date { get; set; }
}
