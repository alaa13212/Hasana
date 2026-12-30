namespace Hasana.Domain.Tasks;

/// <summary>A stored value for one custom field; only the property of the field's kind is set.</summary>
public abstract class FieldValueBase : StoredAnswerBase
{
    public long CustomFieldId { get; set; }

    public CustomField CustomField { get; set; } = null!;

    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public CustomFieldOption? Option { get; set; }
}
