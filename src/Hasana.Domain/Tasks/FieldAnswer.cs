namespace Hasana.Domain.Tasks;

/// <summary>A value given for a field, only the part of the field's kind set; all three null when the value is cleared.</summary>
public readonly record struct FieldAnswer(string? Text, decimal? Number, long? OptionId) : IFieldAnswer
{
    /// <summary>Whether the answer holds no value.</summary>
    public bool IsEmpty => this is { Text: null, Number: null, OptionId: null };

    /// <summary>Whether exactly one part is given, and a text is neither blank nor too long.</summary>
    public bool HasOnePart => this switch
    {
        { Text: { } text, Number: null, OptionId: null } => !string.IsNullOrWhiteSpace(text) && text.Length <= CustomField.MAX_TEXT_LENGTH,
        { Text: null, Number: not null, OptionId: null } or { Text: null, Number: null, OptionId: not null } => true,
        _ => false,
    };
}
