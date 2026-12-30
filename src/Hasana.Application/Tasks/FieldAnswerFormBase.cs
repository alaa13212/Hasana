using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What setting a field's value asks; the answer of the field's kind is used, and no answer clears the value.</summary>
public abstract class FieldAnswerFormBase
{
    public long FieldId { get; set; }

    [MaxTextLength(Refusal.InvalidFieldValue, CustomField.MAX_TEXT_LENGTH)]
    public string Text { get; set; } = string.Empty;

    public decimal? Number { get; set; }

    /// <summary>The id of the option of a Dropdown field.</summary>
    public long? OptionId { get; set; }

    /// <summary>The day of a Date field.</summary>
    public DateOnly? Date { get; set; }

    /// <summary>The length of a Duration field, in whole minutes.</summary>
    public int? Seconds { get; set; }

    /// <summary>The value the form gives, none when the text is blank.</summary>
    public FieldAnswer ToAnswer() => new(string.IsNullOrWhiteSpace(Text) ? null : Text.Trim(), Number, OptionId) { Date = Date, Seconds = Seconds };

    /// <summary>Has the form give the value <paramref name="answer" /> holds.</summary>
    public void Take(IFieldAnswer answer) => (Text, Number, OptionId, Date, Seconds) = (answer.Text ?? string.Empty, answer.Number, answer.OptionId, answer.Date, answer.Seconds);
}
