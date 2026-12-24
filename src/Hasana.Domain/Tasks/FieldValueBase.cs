using System.ComponentModel.DataAnnotations;

namespace Hasana.Domain.Tasks;

/// <summary>A stored value for one custom field; only the property of the field's kind is set.</summary>
public abstract class FieldValueBase : IFieldAnswer
{
    public long CustomFieldId { get; set; }

    [StringLength(CustomField.MAX_TEXT_LENGTH)] public string? Text { get; set; }

    public decimal? Number { get; set; }

    /// <summary>The id of the chosen option of a Dropdown field.</summary>
    public long? OptionId { get; set; }

    public CustomField CustomField { get; set; } = null!;

    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public CustomFieldOption? Option { get; set; }
}
