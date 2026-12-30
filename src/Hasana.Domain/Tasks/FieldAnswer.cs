namespace Hasana.Domain.Tasks;

/// <summary>A value given for a field, only the part of the field's kind set; every part null when the value is cleared.</summary>
public readonly record struct FieldAnswer(string? Text, decimal? Number, long? OptionId) : IFieldAnswer
{
    public DateOnly? Date { get; init; }

    public int? Seconds { get; init; }

    /// <summary>Whether the answer holds no value.</summary>
    public bool IsEmpty => this == default;

    /// <summary>Whether exactly one part is given, a text neither blank nor too long and a duration that can be kept.</summary>
    public bool HasOnePart => Enum.GetValues<CustomFieldKind>().Any(Fits);

    /// <summary>The value <paramref name="answer" /> holds.</summary>
    public static FieldAnswer From(IFieldAnswer answer) => new(answer.Text, answer.Number, answer.OptionId) { Date = answer.Date, Seconds = answer.Seconds };

    /// <summary>Whether the part of <paramref name="kind" /> alone is given, and can be kept.</summary>
    public bool Fits(CustomFieldKind kind) => kind switch
    {
        CustomFieldKind.Text => !string.IsNullOrWhiteSpace(Text) && Text.Length <= CustomField.MAX_TEXT_LENGTH && this == new FieldAnswer(Text, null, null),
        CustomFieldKind.Number => Number is not null && this == new FieldAnswer(null, Number, null),
        CustomFieldKind.Dropdown => OptionId is not null && this == new FieldAnswer(null, null, OptionId),
        CustomFieldKind.Date => Date is not null && this == default(FieldAnswer) with { Date = Date },
        CustomFieldKind.Duration => Seconds is { } seconds && Duration.IsValid(seconds) && this == default(FieldAnswer) with { Seconds = Seconds },
        _ => false,
    };
}
