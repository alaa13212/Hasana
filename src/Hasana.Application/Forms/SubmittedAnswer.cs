namespace Hasana.Application.Forms;

/// <summary>The answer to one question of a Form, only the part of the question's kind set.</summary>
public sealed class SubmittedAnswer
{
    public long QuestionId { get; set; }

    /// <summary>The answer to a text question: a line of plain text, or the Rich text of a long one.</summary>
    public string? Text { get; set; }

    public decimal? Number { get; set; }

    public DateOnly? Date { get; set; }

    /// <summary>The answer to a duration question, in seconds that make whole minutes.</summary>
    public int? Seconds { get; set; }

    /// <summary>The ids of the options picked: one for a single choice or yes or no question, any for a multiple choice one.</summary>
    public List<long>? OptionIds { get; set; }

    /// <summary>The files and links that answer a question for files.</summary>
    public List<AnswerFile>? Files { get; set; }

    /// <summary>The answer with <paramref name="text" /> as its text.</summary>
    public SubmittedAnswer WithText(string text)
    {
        SubmittedAnswer changed = (SubmittedAnswer)MemberwiseClone();
        changed.Text = text;
        return changed;
    }

    /// <summary>The answer with <paramref name="optionIds" /> as the options picked.</summary>
    public SubmittedAnswer WithOptions(List<long>? optionIds)
    {
        SubmittedAnswer changed = (SubmittedAnswer)MemberwiseClone();
        changed.OptionIds = optionIds;
        return changed;
    }
}
