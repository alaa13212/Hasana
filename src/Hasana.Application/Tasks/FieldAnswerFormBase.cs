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
}
