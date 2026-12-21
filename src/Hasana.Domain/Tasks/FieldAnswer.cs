namespace Hasana.Domain.Tasks;

/// <summary>A value given for a field, only the part of the field's kind set; all three null when the value is cleared.</summary>
public readonly record struct FieldAnswer(string? Text, decimal? Number, long? OptionId) : IFieldAnswer
{
    /// <summary>Whether the answer holds no value.</summary>
    public bool IsEmpty => this is { Text: null, Number: null, OptionId: null };
}
