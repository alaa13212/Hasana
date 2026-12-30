using System.ComponentModel.DataAnnotations;

namespace Hasana.Domain.Tasks;

/// <summary>A stored value for a Custom field or for a field of a project template; only the property of the field's kind is set.</summary>
public abstract class StoredAnswerBase : IFieldAnswer
{
    [StringLength(CustomField.MAX_TEXT_LENGTH)] public string? Text { get; set; }

    public decimal? Number { get; set; }

    /// <summary>The id of the chosen option of a Dropdown field.</summary>
    public long? OptionId { get; set; }

    public DateOnly? Date { get; set; }

    /// <summary>The length of a Duration field, in seconds.</summary>
    public int? Seconds { get; set; }

    /// <summary>Replaces the value with <paramref name="answer" />.</summary>
    public void Set(IFieldAnswer answer) => (Text, Number, OptionId, Date, Seconds) = (answer.Text, answer.Number, answer.OptionId, answer.Date, answer.Seconds);
}
